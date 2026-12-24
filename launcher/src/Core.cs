using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace LibertyRebuilt
{
    public static class Paths
    {
        public static readonly string Root = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
        public static readonly string GameFiles = Path.Combine(Root, "game_files");
        public static readonly string Xex = Path.Combine(GameFiles, "default.xex");
        public static readonly string Game = Path.Combine(Root, "game");
        public static readonly string GameExe = Path.Combine(Game, "liberty.exe");
        public static readonly string GameConfig = Path.Combine(Game, "liberty.toml");
        public static readonly string GameLogs = Path.Combine(Game, "logs");
        public static readonly string User = Path.Combine(Game, "user");
        public static readonly string Project = Path.Combine(Root, "project");
        public static readonly string Generated = Path.Combine(Project, "generated\\default");
        public static readonly string Build = Path.Combine(Root, "build");
        public static readonly string Sdk = Path.Combine(Root, "sdk");
        public static readonly string Tools = Path.Combine(Root, "tools");
        public static readonly string Logs = Path.Combine(Root, "logs");
        public static readonly string Mods = Path.Combine(Root, "mods");
        public static readonly string Backups = Path.Combine(Root, "backups");
        public static readonly string LauncherConfig = Path.Combine(Root, "launcher.toml");

        // The newest folder in tools\ whose name starts with the prefix and that has the file (the name carries the version).
        public static string Tool(string prefix, string sub)
        {
            if (!Directory.Exists(Tools)) return null;
            return Directory.GetDirectories(Tools, prefix + "*").OrderByDescending(d => d).Select(d => Path.Combine(d, sub)).FirstOrDefault(File.Exists);
        }

        public static string CMake { get { return Tool("cmake-", "bin\\cmake.exe"); } }
        public static string Ninja { get { return Tool("ninja-", "ninja.exe"); } }
        public static string Clang { get { return Tool("llvm-mingw-", "bin\\clang++.exe"); } }
        public static string Python { get { return Tool("llvm-mingw-", "python\\bin\\python3.exe"); } }
        public static string RexGlue { get { string p = Path.Combine(Sdk, "bin\\rexglue.exe"); return File.Exists(p) ? p : null; } }
    }

    // A flat view of a TOML settings file: "table.key" -> raw TOML value.
    public sealed class TomlFile
    {
        readonly string path;
        readonly List<string> order = new List<string>();
        readonly Dictionary<string, string> values = new Dictionary<string, string>();

        public TomlFile(string path) { this.path = path; Load(); }

        public void Load()
        {
            order.Clear(); values.Clear();
            if (!File.Exists(path)) return;
            string table = "";
            foreach (string source in File.ReadAllLines(path, Encoding.UTF8))
            {
                string line = StripComment(source).Trim();
                if (line.Length == 0) continue;
                if (line[0] == '[' && line[line.Length - 1] == ']')
                {
                    table = Unquote(line.Trim('[', ']').Trim());
                    continue;
                }
                int eq = FindEquals(line);
                if (eq < 0) continue;
                string key = Unquote(line.Substring(0, eq).Trim());
                Put(table.Length == 0 ? key : table + "." + key, line.Substring(eq + 1).Trim());
            }
        }

        static string StripComment(string s)
        {
            char quote = '\0';
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (quote == '"' && c == '\\') { i++; continue; }
                if (quote != '\0') { if (c == quote) quote = '\0'; }
                else if (c == '"' || c == '\'') quote = c;
                else if (c == '#') return s.Substring(0, i);
            }
            return s;
        }

        static int FindEquals(string s)
        {
            char quote = '\0';
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (quote != '\0') { if (c == quote) quote = '\0'; }
                else if (c == '"' || c == '\'') quote = c;
                else if (c == '=') return i;
            }
            return -1;
        }

        static string Unquote(string s)
        {
            if (s.Length >= 2 && s[0] == '\'' && s[s.Length - 1] == '\'') return s.Substring(1, s.Length - 2);
            if (s.Length >= 2 && s[0] == '"' && s[s.Length - 1] == '"')
                return s.Substring(1, s.Length - 2).Replace("\\\"", "\"").Replace("\\\\", "\\");
            return s;
        }

        void Put(string key, string raw)
        {
            if (!values.ContainsKey(key)) order.Add(key);
            values[key] = raw;
        }

        public bool Has(string key) { return values.ContainsKey(key); }
        public string Get(string key, string fallback) { string raw; return values.TryGetValue(key, out raw) ? Unquote(raw) : fallback; }
        public bool GetBool(string key, bool fallback) { string raw; return values.TryGetValue(key, out raw) ? raw == "true" : fallback; }
        public double GetNumber(string key, double fallback)
        {
            double v;
            return double.TryParse(Get(key, ""), NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : fallback;
        }

        public void SetText(string key, string value) { Put(key, "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\""); }
        public void SetRaw(string key, string raw) { Put(key, raw); }
        public void SetBool(string key, bool value) { Put(key, value ? "true" : "false"); }
        public void Remove(string key) { if (values.Remove(key)) order.Remove(key); }

        public void Save()
        {
            var text = new StringBuilder();
            foreach (string key in order) text.Append('"').Append(key).Append("\" = ").Append(values[key]).Append("\r\n");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp = path + ".tmp";
            File.WriteAllText(temp, text.ToString(), new UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(temp, path, null); else File.Move(temp, path);
        }
    }

    public sealed class XexInfo
    {
        public uint TitleId, MediaId, Version, Regions;
        public const uint WantedTitle = 0x545407F2;                              // the same in all regions
        static readonly string[] Tested = { "4A53F9F6-6" };                      // discs that somebody has played

        // The release of the disc, as the files in project\config\discs are named.
        public string Disc { get { return MediaId.ToString("X8") + "-" + Version.ToString("X"); } }
        public bool IsTested { get { return Tested.Contains(Disc); } }
        public string VersionText { get { return (Version >> 28) + "." + ((Version >> 24) & 15) + "." + ((Version >> 8) & 0xFFFF) + "." + (Version & 255); } }

        public string RegionText
        {
            get
            {
                if (Regions == 0) return L.T("unknown region");
                if (Regions == 0xFFFFFFFF) return L.T("all regions");
                var names = new List<string>();
                if ((Regions & 0xFF) != 0) names.Add(L.T("America"));
                if ((Regions & 0xFF0000) != 0) names.Add(L.T("Europe"));
                if ((Regions & 0xFF00) != 0) names.Add(L.T("Asia"));
                return names.Count == 0 ? L.T("unknown region") : string.Join(", ", names);
            }
        }

        static uint Be(byte[] b, int at)
        {
            return ((uint)b[at] << 24) | ((uint)b[at + 1] << 16) | ((uint)b[at + 2] << 8) | b[at + 3];
        }

        public static XexInfo Parse(byte[] head)
        {
            if (head.Length < 0x18 || Be(head, 0) != 0x58455832) throw new InvalidDataException(L.T("default.xex is damaged or is not an XEX2 file."));
            uint count = Be(head, 0x14);
            for (int i = 0; i < count && 0x20 + 8 * i <= head.Length; i++)
            {
                if (Be(head, 0x18 + 8 * i) != 0x40006) continue;
                int at = (int)Be(head, 0x1C + 8 * i);
                if (at + 16 > head.Length) break;
                long security = Be(head, 0x10);
                return new XexInfo
                {
                    MediaId = Be(head, at), Version = Be(head, at + 4), TitleId = Be(head, at + 12),
                    Regions = security + 0x17C <= head.Length ? Be(head, (int)security + 0x178) : 0
                };
            }
            throw new InvalidDataException(L.T("default.xex has no information about the game."));
        }

        public static XexInfo FromFile(string path)
        {
            using (var s = File.OpenRead(path))
            {
                byte[] head = new byte[(int)Math.Min(0x4000, s.Length)];
                int done = 0;
                while (done < head.Length) { int n = s.Read(head, done, head.Length - done); if (n <= 0) break; done += n; }
                return Parse(head);
            }
        }
    }

    public enum StepState { Waiting, Running, Done, Failed }

    public sealed class InstallStep
    {
        public string Title;
        public string Detail;
        public StepState State;
        public double Weight;
    }

    // ISO -> game files -> C++ -> liberty.exe -> game folder.
    public sealed class Installer
    {
        public readonly List<InstallStep> Steps = new List<InstallStep>
        {
            new InstallStep { Title = "Check", Detail = "Free space and the disc image", Weight = 1 },
            new InstallStep { Title = "Tools", Detail = "The SDK, the compiler and CMake, about 260 MB from GitHub", Weight = 15 },
            new InstallStep { Title = "Game files", Detail = "Extracting the contents of the image", Weight = 12 },
            new InstallStep { Title = "Recompilation", Detail = "Translating the PowerPC code of default.xex into C++", Weight = 5 },
            new InstallStep { Title = "Build", Detail = "Compiling the program for Windows", Weight = 80 },
            new InstallStep { Title = "Preparation", Detail = "Game folder and settings", Weight = 2 }
        };

        public double Progress { get; private set; }
        public string Status { get; private set; }
        public string Error { get; private set; }
        public bool Running { get; private set; }
        public event Action Changed;

        volatile bool cancel;
        Process child;
        readonly object gate = new object();

        void Notify() { var h = Changed; if (h != null) h(); }

        public void Cancel()
        {
            cancel = true;
            lock (gate)
            {
                if (child != null && !child.HasExited)
                {
                    try
                    {
                        Process.Start(new ProcessStartInfo("taskkill.exe", "/T /F /PID " + child.Id) { CreateNoWindow = true, UseShellExecute = false }).WaitForExit(5000);
                    }
                    catch (Exception) { }
                }
            }
        }

        public void Start(string iso, int threads)
        {
            if (Running) return;
            Running = true; cancel = false; Error = null; Progress = 0; Status = L.T("Starting");
            foreach (var s in Steps) s.State = StepState.Waiting;
            Notify();
            var worker = new Thread(delegate() { Run(iso, threads); });
            worker.IsBackground = true;
            worker.Start();
        }

        void Run(string iso, int threads)
        {
            int current = 0;
            try
            {
                Directory.CreateDirectory(Paths.Logs);
                Enter(current = 0); Check(iso);
                Enter(current = 1); Toolbox.Fetch(delegate(double part, string status) { Status = status; Report(1, part); }, () => cancel);
                Enter(current = 2); Extract(iso);
                Enter(current = 3); Codegen();
                Enter(current = 4); Compile(threads);
                Enter(current = 5); Stage();
                Steps[5].State = StepState.Done;
                Progress = 1; Status = L.T("Done. The game is installed.");
            }
            catch (OperationCanceledException) { Steps[current].State = StepState.Waiting; Status = L.T("Stopped. You can continue from the same place."); }
            catch (Exception e)
            {
                Steps[current].State = StepState.Failed;
                Error = cancel ? null : e.Message;
                Status = cancel ? L.T("Stopped. You can continue from the same place.") : L.T("Error in the step “{0}”", L.T(Steps[current].Title));
            }
            Running = false;
            Notify();
        }

        void Enter(int index)
        {
            if (cancel) throw new OperationCanceledException();
            for (int i = 0; i < index; i++) Steps[i].State = StepState.Done;
            Steps[index].State = StepState.Running;
            Status = L.T(Steps[index].Detail);
            Report(index, 0);
        }

        void Report(int index, double part)
        {
            double total = Steps.Sum(s => s.Weight), before = Steps.Take(index).Sum(s => s.Weight);
            Progress = (before + Steps[index].Weight * Math.Max(0, Math.Min(1, part))) / total;
            Notify();
        }

        void Check(string iso)
        {
            if (!File.Exists(Path.Combine(Paths.Project, "liberty_manifest.toml"))) throw new FileNotFoundException(L.T("The project folder has no {0}.", "liberty_manifest.toml"));
            long need = (3L << 30) + Toolbox.Missing().Sum(p => p.Size) * 5;       // an archive and its files, which are 3.5 times as big
            XexInfo info;
            otherDisc = false;
            if (!string.IsNullOrEmpty(iso))
            {
                using (var image = new XisoImage(iso))
                {
                    var xex = image.Find("default.xex");
                    if (xex == null) throw new FileNotFoundException(L.T("The image has no default.xex."));
                    info = XexInfo.Parse(image.ReadFile(xex, 0x4000));
                    // Two releases can have files of the same size with other contents.
                    if (File.Exists(Paths.Xex)) otherDisc = !SameDisc(info);
                    foreach (var f in image.Files)
                    {
                        var there = new FileInfo(Path.Combine(Paths.GameFiles, f.Path));
                        if (!there.Exists || there.Length != f.Size) need += f.Size;
                    }
                }
            }
            else
            {
                if (!File.Exists(Paths.Xex)) throw new FileNotFoundException(L.T("There are no game files yet: choose an .iso image."));
                info = XexInfo.FromFile(Paths.Xex);
            }
            if (info.TitleId != XexInfo.WantedTitle)
                throw new InvalidDataException(L.T("This is another game (Title ID {0}). Grand Theft Auto IV (545407F2) is needed.", info.TitleId.ToString("X8")));
            long free = new DriveInfo(Path.GetPathRoot(Paths.Root)).AvailableFreeSpace;
            if (free < need) throw new IOException(L.T("Not enough space: {0} needed, {1} free.", Human(need), Human(free)));
        }

        bool otherDisc;

        static bool SameDisc(XexInfo info)
        {
            try { return XexInfo.FromFile(Paths.Xex).Disc == info.Disc; }
            catch (InvalidDataException) { return false; }
        }

        void Extract(string iso)
        {
            if (string.IsNullOrEmpty(iso)) return;
            using (var image = new XisoImage(iso))
            {
                var clock = Stopwatch.StartNew();
                image.ExtractAll(Paths.GameFiles, otherDisc, delegate(long done, long total, string file)
                {
                    if (clock.ElapsedMilliseconds > 120)
                    {
                        clock.Restart();
                        Status = L.T("{0} of {1} · {2}", Human(done), Human(total), file);
                        Report(2, (double)done / total);
                    }
                    return !cancel;
                });
            }
        }

        // The functions that the game reaches only through pointers differ between the discs. The lists for known discs are
        // part of the project, the others are found after the first build and kept in generated\discs.
        static string PointerList { get { return Path.Combine(Paths.Project, "generated\\functions.toml"); } }
        static string FoundList(string disc) { return Path.Combine(Paths.Project, "generated\\discs\\" + disc + ".toml"); }
        bool unknownDisc;

        void Codegen()
        {
            string disc = XexInfo.FromFile(Paths.Xex).Disc;
            string known = Path.Combine(Paths.Project, "config\\discs\\" + disc + ".toml");
            if (!File.Exists(known)) known = FoundList(disc);
            unknownDisc = !File.Exists(known);
            UsePointerList(unknownDisc ? "[functions]\n" : File.ReadAllText(known));
            Translate();
        }

        // An unchanged file keeps its time, so that nothing is built again.
        static void UsePointerList(string text)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(PointerList));
            if (!File.Exists(PointerList) || File.ReadAllText(PointerList) != text) File.WriteAllText(PointerList, text);
        }

        void FindPointers(int threads)
        {
            Status = L.T("A new version of the disc: looking for functions that the game hides");
            Notify();
            string disc = XexInfo.FromFile(Paths.Xex).Disc, image = Path.Combine(Paths.Project, "generated\\image.bin"), scratch = Path.Combine(Paths.Project, "generated\\scan");
            Directory.CreateDirectory(Path.GetDirectoryName(FoundList(disc)));
            if (File.Exists(image)) File.Delete(image);
            // The program writes the unpacked code of the game and ends before the game starts.
            RunTool(Path.Combine(Paths.Build, "liberty.exe"), "--title.game_root=\"" + Paths.GameFiles + "\" --ui.fullscreen=false --apu.mute=true --app.user_root=\"" + scratch + "\" --app.log_root=\"" + scratch + "\"",
                Paths.Build, "image.log", null, image);
            string found = FoundList(disc) + ".new";
            RunTool(Paths.Python, "-I tools\\find_functions.py generated\\image.bin generated\\default\\liberty_register.cpp \"" + found + "\"", Paths.Project, "scan.log", null);
            File.Delete(image);
            if (Directory.Exists(scratch)) Directory.Delete(scratch, true);
            if (File.Exists(FoundList(disc))) File.Delete(FoundList(disc));
            File.Move(found, FoundList(disc));
            string text = File.ReadAllText(FoundList(disc));
            unknownDisc = false;
            if (!text.Contains("0x")) return;
            UsePointerList(text);
            Translate();
            Compile(threads);
        }

        void Translate()
        {
            RunTool(Paths.RexGlue, "codegen liberty_manifest.toml", Paths.Project, "codegen.log", delegate(string line)
            {
                var m = Regex.Match(line, @"phase\s+default\.xex: (\w+)");
                if (!m.Success) return;
                int at = Array.IndexOf(new[] { "Register", "Scan", "Discover", "GapFill", "Merge", "Validate", "Write" }, m.Groups[1].Value);
                if (at >= 0 && Steps[3].State == StepState.Running) Report(3, (at + 1) / 8.0);
            });
            Status = L.T("Finding the functions for the fixes");
            Notify();
            RunTool(Paths.Python, "-I tools\\match_functions.py generated\\default config\\signatures.json generated\\addresses.h", Paths.Project, "fixes.log", null);
        }

        void Compile(int threads)
        {
            string buildFile = Path.Combine(Paths.Build, "build.ninja"), cache = Path.Combine(Paths.Build, "CMakeCache.txt");
            // CMake writes full paths, so after a move of the whole folder the build starts anew.
            if (File.Exists(cache) && !File.ReadAllLines(cache).Contains("CMAKE_HOME_DIRECTORY:INTERNAL=" + Paths.Project.Replace('\\', '/'), StringComparer.OrdinalIgnoreCase)) Directory.Delete(Paths.Build, true);
            if (!File.Exists(buildFile))
            {
                Status = L.T("Setting up CMake");
                Notify();
                RunTool(Paths.CMake, "-S \"" + Paths.Project + "\" -B \"" + Paths.Build + "\" -G Ninja -DCMAKE_BUILD_TYPE=Release" +
                    " -DCMAKE_CXX_COMPILER=clang++ \"-DCMAKE_PREFIX_PATH=" + Paths.Sdk + "\" -DCMAKE_CXX_FLAGS=-march=x86-64-v3",
                    Paths.Root, "configure.log", null);
            }
            var clock = Stopwatch.StartNew();
            RunTool(Paths.CMake, "--build \"" + Paths.Build + "\"" + (threads > 0 ? " --parallel " + threads : ""), Paths.Root, "build.log", delegate(string line)
            {
                var m = Regex.Match(line, @"^\[(\d+)/(\d+)\]");
                if (!m.Success) return;
                int done = int.Parse(m.Groups[1].Value), total = int.Parse(m.Groups[2].Value);
                string left = "";
                if (done > 12 && total > 40)
                {
                    int minutes = (int)Math.Ceiling(clock.Elapsed.TotalMinutes / done * (total - done));
                    left = L.T("File {0} of {1} · about {2} min left", done, total, minutes);
                }
                Status = left.Length > 0 ? left : L.T("File {0} of {1}", done, total);
                Report(4, (double)done / total);
            });
            if (unknownDisc) FindPointers(threads);
        }

        void Stage()
        {
            Directory.CreateDirectory(Paths.Game);
            string exe = Path.Combine(Paths.Build, "liberty.exe");
            if (!File.Exists(exe)) throw new FileNotFoundException(L.T("The build ended without {0}. See logs\\build.log.", "liberty.exe"));
            foreach (string file in Directory.GetFiles(Paths.Build).Where(f => f.EndsWith(".exe") || f.EndsWith(".dll")))
                File.Copy(file, Path.Combine(Paths.Game, Path.GetFileName(file)), true);
            if (!File.Exists(Paths.GameConfig)) Defaults.Write();
            var own = new TomlFile(Paths.LauncherConfig);
            own.SetText("built_from", Updater.ProjectHash());
            own.Save();
        }

        // image: the program writes the image of the game there and ends.
        void RunTool(string exe, string args, string folder, string log, Action<string> onLine, string image = null)
        {
            var start = new ProcessStartInfo(exe, args)
            {
                WorkingDirectory = folder, UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
            };
            start.EnvironmentVariables["PATH"] = string.Join(";", new[]
            {
                Path.GetDirectoryName(Paths.Clang), Path.GetDirectoryName(Paths.CMake), Path.GetDirectoryName(Paths.Ninja),
                Path.Combine(Paths.Sdk, "bin"), Environment.GetEnvironmentVariable("PATH")
            });
            if (image != null) start.EnvironmentVariables["LIBERTY_DUMP_IMAGE"] = image;
            var tail = new Queue<string>();
            using (var writer = new StreamWriter(Path.Combine(Paths.Logs, log), false, new UTF8Encoding(false)))
            using (var process = new Process { StartInfo = start })
            {
                DataReceivedEventHandler sink = delegate(object o, DataReceivedEventArgs e)
                {
                    if (e.Data == null) return;
                    lock (tail)
                    {
                        writer.WriteLine(e.Data);
                        if (Regex.IsMatch(e.Data, "error|Failed", RegexOptions.IgnoreCase)) { tail.Enqueue(e.Data); if (tail.Count > 4) tail.Dequeue(); }
                        if (onLine != null) onLine(e.Data);
                    }
                };
                process.OutputDataReceived += sink;
                process.ErrorDataReceived += sink;
                process.Start();
                try { process.PriorityClass = ProcessPriorityClass.BelowNormal; } catch (Exception) { }
                lock (gate) child = process;
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();
                process.WaitForExit();
                lock (gate) child = null;
                if (cancel) throw new OperationCanceledException();
                if (process.ExitCode != 0 || (image != null && !File.Exists(image)))
                    throw new InvalidOperationException(L.T("{0} ended with code {1}. Details are in logs\\{2}.", Path.GetFileName(exe), process.ExitCode, log) + "\n" + string.Join("\n", tail));
            }
        }

        public static string Human(long bytes)
        {
            return bytes >= 1L << 30 ? L.T("{0} GB", (bytes / (double)(1L << 30)).ToString("0.0")) : bytes >= 1L << 20 ? L.T("{0} MB", (bytes / (double)(1L << 20)).ToString("0")) : L.T("{0} KB", bytes >> 10);
        }
    }
}
