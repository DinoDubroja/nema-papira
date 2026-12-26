// Finding printers and reading whether they have paper.
using System;
using System.Collections.Generic;
using System.Drawing.Printing;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32;

enum Paper { Unknown, Ok, Out }

class PrinterReading
{
    public string Name = "", Port = "", Host = "", Source = "";
    public Paper Spooler = Paper.Unknown, Network = Paper.Unknown;
    public bool NetPending;
    public string JobText = ""; // status text from the printer maker's driver, if any
    public uint RawPrinter, RawJobs; // status bits exactly as Windows reports them

    // PDF writers, fax and remote-desktop printers. They are only left out of the settings list.
    public bool IsVirtual
    {
        get
        {
            string p = Port.ToLowerInvariant();
            foreach (string s in new[] { "portprompt:", "nul:", "shrfax:", "file:", "xpsport:", "ad_port", "microsoft.office", "ts0" })
                if (p.StartsWith(s)) return true;
            return false;
        }
    }

    static readonly string[] PrinterBits = { "paused", "error", "deleting", "paper jam", "OUT OF PAPER", "manual feed", "paper problem", "offline",
        "io active", "busy", "printing", "output bin full", "not available", "waiting", "processing", "initializing", "warming up", "toner low",
        "no toner", "page punt", "needs attention", "out of memory", "door open", "server unknown", "power save" };
    static readonly string[] JobBits = { "paused", "error", "deleting", "spooling", "printing", "offline", "OUT OF PAPER", "printed", "deleted",
        "blocked", "needs attention", "restart", "complete", "retained" };

    public static string Words(uint v, string[] names)
    {
        if (v == 0) return "nothing to report";
        var o = new List<string>();
        for (int i = 0; i < 32; i++) if ((v & (1u << i)) != 0) o.Add(i < names.Length ? names[i] : "bit " + i);
        return string.Join(", ", o.ToArray()) + " (0x" + v.ToString("X") + ")";
    }
    public string PrinterWords { get { return Words(RawPrinter, PrinterBits); } }
    public string JobWords { get { return Words(RawJobs, JobBits) + (JobText == "" ? "" : ", driver text \"" + JobText + "\""); } }
    public string NetWords
    {
        get { return Host == "" ? "no network address" : NetPending ? Host + " (asking...)" : Network == Paper.Unknown ? Host + " not answering" : Host + (Network == Paper.Out ? " OUT OF PAPER" : " paper OK") + " (" + Source + ")"; }
    }
}

// ---------- 1. Windows print queue ----------
static class Spooler
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct PRINTER_INFO_2
    {
        public string pServerName, pPrinterName, pShareName, pPortName, pDriverName, pComment, pLocation;
        public IntPtr pDevMode;
        public string pSepFile, pPrintProcessor, pDatatype, pParameters;
        public IntPtr pSecurityDescriptor;
        public uint Attributes, Priority, DefaultPriority, StartTime, UntilTime, Status, cJobs, AveragePPM;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct JOB_INFO_1
    {
        public uint JobId;
        public string pPrinterName, pMachineName, pUserName, pDocument, pDatatype, pStatus;
        public uint Status, Priority, Position, TotalPages, PagesPrinted;
        public ushort y, mo, dow, d, h, mi, s, ms;
    }

    [DllImport("winspool.drv", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "EnumPrintersW")]
    static extern bool EnumPrinters(uint flags, string name, uint level, IntPtr buf, uint cb, out uint needed, out uint returned);
    [DllImport("winspool.drv", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "OpenPrinterW")]
    static extern bool OpenPrinter(string name, out IntPtr h, IntPtr defaults);
    [DllImport("winspool.drv", SetLastError = true)]
    static extern bool ClosePrinter(IntPtr h);
    [DllImport("winspool.drv", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "EnumJobsW")]
    static extern bool EnumJobs(IntPtr h, uint first, uint count, uint level, IntPtr buf, uint cb, out uint needed, out uint returned);

    [DllImport("winspool.drv", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "GetPrinterW")]
    static extern bool GetPrinter(IntPtr h, uint level, IntPtr buf, uint cb, out uint needed);

    const uint LOCAL_AND_CONNECTED = 0x2 | 0x4;
    const uint PRINTER_STATUS_PAPER_OUT = 0x10;
    const uint JOB_STATUS_PAPEROUT = 0x40;

    // Three independent ways to get the list, because a PC where one fails should still work.
    // "problem" says what went wrong with the ones that failed.
    public static List<PrinterReading> Read(out string problem)
    {
        var notes = new List<string>();
        var list = new List<PrinterReading>();
        try { list = ReadAll(notes); }
        catch (Exception ex) { notes.Add("list: " + ex.GetType().Name + " " + ex.Message); }
        if (list.Count == 0)
        {
            var names = new List<string>();
            try { foreach (string n in PrinterSettings.InstalledPrinters) names.Add(n); }
            catch (Exception ex) { notes.Add("names: " + ex.GetType().Name + " " + ex.Message); }
            if (names.Count == 0)
            {
                notes.Add("names: none");
                try
                {
                    using (var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Print\Printers"))
                        if (k != null) names.AddRange(k.GetSubKeyNames());
                }
                catch (Exception ex) { notes.Add("registry: " + ex.GetType().Name + " " + ex.Message); }
            }
            foreach (string n in names)
            {
                try { list.Add(ReadOne(n, notes)); }
                catch (Exception ex) { notes.Add(n + ": " + ex.GetType().Name + " " + ex.Message); }
            }
        }
        problem = string.Join("; ", notes.ToArray());
        return list;
    }

    static string WinError()
    {
        int e = Marshal.GetLastWin32Error();
        return "Windows error " + e + " (" + new System.ComponentModel.Win32Exception(e).Message + ")";
    }

    static List<PrinterReading> ReadAll(List<string> notes)
    {
        var list = new List<PrinterReading>();
        uint needed, count;
        if (!EnumPrinters(LOCAL_AND_CONNECTED, null, 2, IntPtr.Zero, 0, out needed, out count) && needed == 0) notes.Add("list size: " + WinError());
        if (needed == 0) return list;
        needed += 4096; // room in case a printer is added between the calls
        IntPtr buf = Marshal.AllocHGlobal((int)needed);
        try
        {
            uint n2;
            if (!EnumPrinters(LOCAL_AND_CONNECTED, null, 2, buf, needed, out n2, out count)) { notes.Add("list: " + WinError()); return list; }
            int size = Marshal.SizeOf(typeof(PRINTER_INFO_2));
            for (int i = 0; i < count; i++)
                list.Add(Convert((PRINTER_INFO_2)Marshal.PtrToStructure(new IntPtr(buf.ToInt64() + (long)i * size), typeof(PRINTER_INFO_2))));
        }
        finally { Marshal.FreeHGlobal(buf); }
        return list;
    }

    static PrinterReading ReadOne(string name, List<string> notes)
    {
        var r = new PrinterReading();
        r.Name = name;
        IntPtr h;
        if (!OpenPrinter(name, out h, IntPtr.Zero)) { notes.Add(name + ": " + WinError()); return r; }
        try
        {
            uint needed;
            GetPrinter(h, 2, IntPtr.Zero, 0, out needed);
            if (needed == 0) { notes.Add(name + ": " + WinError()); return r; }
            IntPtr buf = Marshal.AllocHGlobal((int)needed + 1024);
            try
            {
                uint n2;
                if (!GetPrinter(h, 2, buf, needed + 1024, out n2)) { notes.Add(name + ": " + WinError()); return r; }
                return Convert((PRINTER_INFO_2)Marshal.PtrToStructure(buf, typeof(PRINTER_INFO_2)));
            }
            finally { Marshal.FreeHGlobal(buf); }
        }
        finally { ClosePrinter(h); }
    }

    public static bool SaysPaperOut(string text)
    {
        foreach (string s in new[] { "paper out", "out of paper", "no paper", "paper empty", "nema papira" })
            if (text.IndexOf(s, StringComparison.OrdinalIgnoreCase) >= 0) return true;
        return false;
    }

    static PrinterReading Convert(PRINTER_INFO_2 p)
    {
        var r = new PrinterReading();
        r.Name = p.pPrinterName ?? "";
        r.Port = p.pPortName ?? "";
        r.Host = PortHost.Find(r.Port, p.pLocation);
        r.RawPrinter = p.Status;
        if (p.cJobs > 0) r.RawJobs = JobStatusBits(r.Name, out r.JobText);
        bool isOut = (r.RawPrinter & PRINTER_STATUS_PAPER_OUT) != 0 || (r.RawJobs & JOB_STATUS_PAPEROUT) != 0 || SaysPaperOut(r.JobText);
        r.Spooler = isOut ? Paper.Out : Paper.Ok;
        return r;
    }

    static uint JobStatusBits(string printer, out string text)
    {
        uint bits = 0;
        text = "";
        IntPtr h;
        if (!OpenPrinter(printer, out h, IntPtr.Zero)) return 0;
        try
        {
            uint needed, count;
            EnumJobs(h, 0, 50, 1, IntPtr.Zero, 0, out needed, out count);
            if (needed == 0) return 0;
            needed += 4096;
            IntPtr buf = Marshal.AllocHGlobal((int)needed);
            try
            {
                uint n2;
                if (!EnumJobs(h, 0, 50, 1, buf, needed, out n2, out count)) return 0;
                int size = Marshal.SizeOf(typeof(JOB_INFO_1));
                for (int i = 0; i < count; i++)
                {
                    var j = (JOB_INFO_1)Marshal.PtrToStructure(new IntPtr(buf.ToInt64() + (long)i * size), typeof(JOB_INFO_1));
                    { bits |= j.Status; if (!string.IsNullOrEmpty(j.pStatus) && text.Length < 200 && !text.Contains(j.pStatus)) text += (text == "" ? "" : " / ") + j.pStatus; }
                }
            }
            finally { Marshal.FreeHGlobal(buf); }
        }
        finally { ClosePrinter(h); }
        return bits;
    }
}

// Works out a network printer's address from its Windows port.
static class PortHost
{
    public static string Find(string port, string location)
    {
        string found = FromText(port, location);
        if (found != "" || string.IsNullOrEmpty(port)) return found;
        // Each port type (Standard TCP/IP, EpsonNet Print Port, ...) keeps its own list of ports in the registry.
        try
        {
            using (var monitors = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Print\Monitors"))
                if (monitors != null)
                    foreach (string m in monitors.GetSubKeyNames())
                        try
                        {
                            using (var k = monitors.OpenSubKey(m + @"\Ports\" + port))
                            {
                                string a = Address(k, 0);
                                if (a != "") return a;
                            }
                        }
                        catch { }
        }
        catch { }
        return "";
    }

    public static string Address(RegistryKey k, int depth)
    {
        if (k == null) return "";
        foreach (string v in new[] { "HostName", "IPAddress" })
        {
            string s = k.GetValue(v) as string;
            if (!string.IsNullOrEmpty(s) && s.Trim() != "0.0.0.0") return s.Trim();
        }
        foreach (string v in k.GetValueNames())
        {
            string s = FromText(k.GetValue(v) as string, null);
            if (s != "" && s != "0.0.0.0" && !s.StartsWith("255.")) return s;
        }
        if (depth < 2)
            foreach (string sub in k.GetSubKeyNames())
                using (var c = k.OpenSubKey(sub)) { string s = Address(c, depth + 1); if (s != "") return s; }
        return "";
    }

    public static string FromText(string port, string location)
    {
        // WSD and IPP printers keep their web address in the Location field.
        foreach (string s in new[] { port, location })
        {
            Uri u;
            if (s != null && s.Contains("://") && Uri.TryCreate(s.Trim(), UriKind.Absolute, out u) && u.Host.Length > 0) return u.Host;
        }
        string t = (port ?? "").Trim();
        if (t.StartsWith("IP_", StringComparison.OrdinalIgnoreCase)) t = t.Substring(3);
        IPAddress ip;
        if (t.Split(new[] { '.' }).Length == 4 && IPAddress.TryParse(t, out ip)) return t;
        return "";
    }
}

// ---------- 2. Ask network printers directly ----------
static class NetPrinter
{
    class Backoff { public int Fails; public DateTime Next; }
    static readonly Dictionary<string, Backoff> backoff = new Dictionary<string, Backoff>(StringComparer.OrdinalIgnoreCase);

    public static Paper Read(string host, out string source)
    {
        source = "";
        Backoff b;
        if (!backoff.TryGetValue(host, out b)) backoff[host] = b = new Backoff();
        if (DateTime.UtcNow < b.Next) return Paper.Unknown;

        Paper p = Snmp(host, 161, 1200);
        if (p != Paper.Unknown) source = "SNMP";
        else
        {
            p = Ipp(host, 631, 2000);
            if (p != Paper.Unknown) source = "IPP";
        }
        if (p != Paper.Unknown) { b.Fails = 0; b.Next = DateTime.MinValue; }
        else if (++b.Fails >= 3) b.Next = DateTime.UtcNow.AddSeconds(60); // switched off or not talking: ask less often
        return p;
    }

    // SNMP v1 GET hrPrinterDetectedErrorState (1.3.6.1.2.1.25.3.5.1.2.1), RFC 2790. Bit 1 = noPaper.
    static byte[] BuildSnmp()
    {
        var oid = new byte[] { 0x2B, 6, 1, 2, 1, 25, 3, 5, 1, 2, 1 };
        var vb = Tlv(0x30, Cat(Tlv(6, oid), new byte[] { 5, 0 }));
        var pdu = Tlv(0xA0, Cat(new byte[] { 2, 2, 0x50, 0x4F, 2, 1, 0, 2, 1, 0 }, Tlv(0x30, vb)));
        return Tlv(0x30, Cat(new byte[] { 2, 1, 0 }, Tlv(4, Encoding.ASCII.GetBytes("public")), pdu));
    }
    static byte[] Tlv(byte tag, byte[] v) { return Cat(new byte[] { tag, (byte)v.Length }, v); }
    static byte[] Cat(params byte[][] parts)
    {
        var o = new List<byte>();
        foreach (var p in parts) o.AddRange(p);
        return o.ToArray();
    }

    static IPAddress Resolve(string host)
    {
        IPAddress ip;
        if (IPAddress.TryParse(host.Trim('[', ']'), out ip)) return ip;
        foreach (var a in Dns.GetHostAddresses(host)) if (a.AddressFamily == AddressFamily.InterNetwork) return a;
        throw new SocketException();
    }

    public static Paper Snmp(string host, int port, int timeoutMs)
    {
        try
        {
            IPAddress ip = Resolve(host);
            using (var u = new UdpClient(ip.AddressFamily))
            {
                u.Client.ReceiveTimeout = timeoutMs;
                u.Connect(new IPEndPoint(ip, port));
                byte[] q = BuildSnmp();
                u.Send(q, q.Length);
                IPEndPoint from = null;
                return ParseSnmp(u.Receive(ref from));
            }
        }
        catch { return Paper.Unknown; }
    }

    // Enter the TLV at pos; returns its tag, value start and length.
    static int Tag(byte[] d, ref int pos, out int len)
    {
        int tag = d[pos++];
        len = d[pos++];
        if ((len & 0x80) != 0)
        {
            int n = len & 0x7F; len = 0;
            if (n > 3) throw new FormatException();
            while (n-- > 0) len = (len << 8) | d[pos++];
        }
        if (pos + len > d.Length) throw new FormatException();
        return tag;
    }

    public static Paper ParseSnmp(byte[] d)
    {
        int p = 0, len;
        if (Tag(d, ref p, out len) != 0x30) return Paper.Unknown;
        Tag(d, ref p, out len); p += len;                          // version
        Tag(d, ref p, out len); p += len;                          // community
        if (Tag(d, ref p, out len) != 0xA2) return Paper.Unknown;   // response
        Tag(d, ref p, out len); p += len;                          // request id
        Tag(d, ref p, out len);
        for (int i = 0; i < len; i++) if (d[p + i] != 0) return Paper.Unknown; // error status
        p += len;
        Tag(d, ref p, out len); p += len;                          // error index
        Tag(d, ref p, out len);                                    // varbind list
        Tag(d, ref p, out len);                                    // varbind
        Tag(d, ref p, out len); p += len;                          // OID
        if (Tag(d, ref p, out len) != 0x04) return Paper.Unknown;
        if (len == 0) return Paper.Ok;                             // no errors at all
        return (d[p] & 0x40) != 0 ? Paper.Out : Paper.Ok;
    }

    // IPP Get-Printer-Attributes, printer-state-reasons (RFC 8011).
    public static Paper Ipp(string host, int port, int timeoutMs)
    {
        try
        {
            var ms = new List<byte>(new byte[] { 1, 1, 0, 0x0B, 0, 0, 0, 1, 1 });
            Attr(ms, 0x47, "attributes-charset", "utf-8");
            Attr(ms, 0x48, "attributes-natural-language", "en");
            Attr(ms, 0x45, "printer-uri", "ipp://" + host + "/ipp/print");
            Attr(ms, 0x44, "requested-attributes", "printer-state-reasons");
            ms.Add(3);
            byte[] body = ms.ToArray();
            var req = (HttpWebRequest)WebRequest.Create("http://" + host + ":" + port + "/ipp/print");
            req.Method = "POST";
            req.ContentType = "application/ipp";
            req.Proxy = null;
            req.AllowAutoRedirect = false;
            req.Timeout = req.ReadWriteTimeout = timeoutMs;
            req.ServicePoint.Expect100Continue = false;
            req.ContentLength = body.Length;
            using (var s = req.GetRequestStream()) s.Write(body, 0, body.Length);
            using (var resp = req.GetResponse())
            using (var s = resp.GetResponseStream())
            {
                var o = new MemoryStream();
                var b = new byte[4096];
                int n;
                while (o.Length < 262144 && (n = s.Read(b, 0, b.Length)) > 0) o.Write(b, 0, n);
                return ParseIpp(o.ToArray());
            }
        }
        catch { return Paper.Unknown; }
    }

    static void Attr(List<byte> o, byte tag, string name, string value)
    {
        o.Add(tag);
        foreach (string s in new[] { name, value })
        {
            byte[] b = Encoding.UTF8.GetBytes(s);
            o.Add((byte)(b.Length >> 8)); o.Add((byte)b.Length); o.AddRange(b);
        }
    }

    public static Paper ParseIpp(byte[] d)
    {
        if (d.Length < 9 || d[2] != 0) return Paper.Unknown; // status 0x00xx = success
        int p = 8; string name = ""; bool seen = false;
        while (p < d.Length && d[p] != 3)
        {
            byte tag = d[p++];
            if (tag < 0x10) continue; // group delimiter
            int nl = (d[p] << 8) | d[p + 1]; p += 2;
            if (nl > 0) name = Encoding.UTF8.GetString(d, p, nl);
            p += nl;
            int vl = (d[p] << 8) | d[p + 1]; p += 2;
            if (name == "printer-state-reasons")
            {
                seen = true;
                string v = Encoding.UTF8.GetString(d, p, vl);
                if (v.StartsWith("media-empty") || v.StartsWith("media-needed")) return Paper.Out;
            }
            p += vl;
        }
        return seen ? Paper.Ok : Paper.Unknown;
    }
}

// Asks network printers on a separate thread, so a slow or sleeping one never delays the Windows queue check.
class NetWatcher
{
    class Result { public Paper Paper; public string Source; }
    readonly Dictionary<string, Result> results = new Dictionary<string, Result>(StringComparer.OrdinalIgnoreCase);
    readonly object gate = new object();

    public void Start()
    {
        var t = new Thread(Loop);
        t.IsBackground = true;
        t.Start();
    }

    // Fills in the latest answer for a host, and adds the host to the list to ask.
    public void Fill(PrinterReading r)
    {
        if (r.Host == "") return;
        lock (gate)
        {
            Result x;
            if (!results.TryGetValue(r.Host, out x)) { results[r.Host] = null; x = null; }
            r.NetPending = x == null;
            if (x != null) { r.Network = x.Paper; r.Source = x.Source; }
        }
    }

    void Loop()
    {
        while (true)
        {
            string[] hosts;
            lock (gate) { hosts = new string[results.Count]; results.Keys.CopyTo(hosts, 0); }
            foreach (string h in hosts)
            {
                var x = new Result();
                try { x.Paper = NetPrinter.Read(h, out x.Source); }
                catch (Exception ex) { Diag.Log("net " + h, "asking " + h + ": " + ex.Message); }
                lock (gate) results[h] = x;
            }
            Thread.Sleep(hosts.Length == 0 ? 500 : 3000);
        }
    }
}

// ---------- 3. Turns readings into "just ran out" / "refilled" ----------
class PaperTracker
{
    class St { public bool Out; public int OkCount; public bool Net; }
    readonly Dictionary<string, St> states = new Dictionary<string, St>();

    // Returns +1 the moment paper runs out, -1 when it is back, 0 otherwise.
    public int Update(string key, Paper spooler, Paper network)
    {
        St s;
        if (!states.TryGetValue(key, out s)) states[key] = s = new St();
        if (network != Paper.Unknown) s.Net = true;

        if (spooler == Paper.Out || network == Paper.Out)
        {
            s.OkCount = 0;
            if (s.Out) return 0;
            s.Out = true;
            return 1;
        }
        if (spooler == Paper.Unknown && network == Paper.Unknown) return 0;
        // A printer that has stopped answering has not necessarily been refilled.
        if (s.Net && network == Paper.Unknown) return 0;
        if (s.Out && ++s.OkCount >= 2) { s.Out = false; return -1; }
        return 0;
    }

    public bool IsOut(string key) { St s; return states.TryGetValue(key, out s) && s.Out; }

    public void KeepOnly(HashSet<string> keys)
    {
        foreach (string k in new List<string>(states.Keys)) if (!keys.Contains(k)) states.Remove(k);
    }
}

// Runs the checks on a background thread and keeps the latest picture for the rest of the app.
class PrinterMonitor
{
    readonly object gate = new object();
    readonly NetWatcher net = new NetWatcher();
    List<PrinterReading> printers = new List<PrinterReading>();
    List<string> outNames = new List<string>();
    string problem = "";
    bool ready, newlyOut;
    DateTime lastBeat = DateTime.UtcNow, lastRescue = DateTime.MinValue;
    int generation;

    public void Start() { net.Start(); StartThread(); }

    void StartThread()
    {
        int mine = Interlocked.Increment(ref generation);
        var t = new Thread(delegate() { Watch(mine); });
        t.IsBackground = true;
        t.Name = "printer check";
        t.Start();
    }

    public List<PrinterReading> Printers { get { lock (gate) return new List<PrinterReading>(printers); } }
    public List<string> OutNames { get { lock (gate) return new List<string>(outNames); } }
    public string Problem { get { lock (gate) return problem; } }
    public bool Ready { get { lock (gate) return ready; } }

    // True once for every time a watched printer has just run out.
    public bool TakeNewlyOut() { lock (gate) { bool b = newlyOut; newlyOut = false; return b; } }

    // The Windows print service can hang a caller for good. If a check has not come back, start a fresh one.
    public void RescueIfStuck()
    {
        lock (gate)
        {
            if ((DateTime.UtcNow - lastBeat).TotalSeconds < 90 || (DateTime.UtcNow - lastRescue).TotalMinutes < 5) return;
            lastRescue = DateTime.UtcNow;
        }
        Diag.Write("the Windows print service has not answered for 90 seconds; starting a new check");
        StartThread();
    }

    void Watch(int mine)
    {
        var tracker = new PaperTracker();
        while (Thread.VolatileRead(ref generation) == mine)
        {
            try { Check(tracker, mine); }
            catch (Exception ex)
            {
                // The print service may be restarting; note it and try again next round.
                lock (gate) { problem = ex.GetType().Name + ": " + ex.Message; ready = true; lastBeat = DateTime.UtcNow; }
                Diag.Log("watch", "checking printers: " + ex);
            }
            Thread.Sleep(3000);
        }
    }

    void Check(PaperTracker tracker, int mine)
    {
        string trouble;
        List<PrinterReading> now = Spooler.Read(out trouble);
        if (Thread.VolatileRead(ref generation) != mine) return;
        foreach (var r in now) net.Fill(r);
        if (trouble != "") Diag.Log("problem", "reading printers: " + trouble);
        foreach (var r in now)
            Diag.Log("printer " + r.Name, r.Name + " [" + r.Port + "]  printer: " + r.PrinterWords + " | print jobs: " + r.JobWords + " | network: " + r.NetWords);

        // Two queues for one physical printer count as one printer.
        HashSet<string> ignored = Config.IgnoredPrinters;
        var groups = new Dictionary<string, PrinterReading>();
        foreach (var r in now)
        {
            if (ignored.Contains(r.Name)) continue;
            string key = r.Host != "" ? "host:" + r.Host.ToLowerInvariant() : "name:" + r.Name;
            PrinterReading g;
            if (!groups.TryGetValue(key, out g))
            {
                g = new PrinterReading();
                g.Name = r.Name; g.Spooler = r.Spooler; g.Network = r.Network;
                groups[key] = g;
            }
            else if (r.Spooler == Paper.Out) g.Spooler = Paper.Out;
        }
        // An empty list together with an error means "could not look", not "all printers are gone".
        if (now.Count > 0 || trouble == "") tracker.KeepOnly(new HashSet<string>(groups.Keys));

        bool ranOut = false;
        var names = new List<string>();
        foreach (var g in groups)
        {
            int change = tracker.Update(g.Key, g.Value.Spooler, g.Value.Network);
            if (change > 0) { ranOut = true; Diag.Write("OUT OF PAPER: " + g.Value.Name); }
            if (change < 0) Diag.Write("refilled: " + g.Value.Name);
            if (tracker.IsOut(g.Key)) names.Add(g.Value.Name);
        }
        lock (gate)
        {
            if (now.Count > 0 || trouble == "") { printers = now; outNames = names; }
            problem = trouble; ready = true; lastBeat = DateTime.UtcNow;
            if (ranOut) newlyOut = true;
        }
    }
}
