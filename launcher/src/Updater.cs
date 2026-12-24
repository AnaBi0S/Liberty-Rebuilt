using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace LibertyRebuilt
{
    public enum UpdateState { Idle, Checking, Downloading, Latest, Ready, GitOnly, Failed }

    // New versions of the launcher and of the project come from the releases on GitHub. A release replaces only the
    // files it consists of: the game, the saves, the settings, the SDK and the tools are never touched.
    public static class Updater
    {
        public const string Site = "https://github.com/AnaBi0S/Liberty-Rebuilt";
        const string Feed = "https://api.github.com/repos/AnaBi0S/Liberty-Rebuilt/releases/latest";

        static readonly string Folder = Path.Combine(Paths.Root, "update");
        static readonly string New = Path.Combine(Folder, "new");
        static readonly string Previous = Path.Combine(Folder, "previous");
        static readonly string Mark = Path.Combine(Folder, "ready.txt");
        static readonly string[] RootFiles = { "LibertyRebuilt.exe", "LICENSE", "README.md", "README.ru.md", "CHANGELOG.md" };
        static readonly string[] Folders = { "launcher\\", "project\\" };
        static readonly string[] Made = { "project\\generated\\", "project\\out\\" };      // made on this computer from the disc

        public static UpdateState State { get; private set; }
        public static string Version { get; private set; }
        public static string Error { get; private set; }
        public static event Action Changed;

        static void Set(UpdateState state, string error = null)
        {
            State = state; Error = error;
            var h = Changed; if (h != null) h();
        }

        public static string Current
        {
            get { return Assembly.GetExecutingAssembly().GetName().Version.ToString(3); }
        }

        static bool IsNewer(string version)
        {
            Version there;
            return System.Version.TryParse(version, out there) && there > new Version(Current);
        }

        // ---- Look and download ----------------------------------------------------------------------------------

        public static void Check()
        {
            if (State == UpdateState.Checking || State == UpdateState.Downloading || State == UpdateState.Ready) return;
            Set(UpdateState.Checking);
            var worker = new Thread(delegate()
            {
                try { Look(); }
                catch (Exception e) { Set(UpdateState.Failed, L.T("Could not check for updates: {0}", e.Message)); }
            });
            worker.IsBackground = true;
            worker.Start();
        }

        public static HttpWebRequest Ask(string url)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var request = (HttpWebRequest)WebRequest.Create(url);
            request.UserAgent = "LibertyRebuilt-Launcher";
            request.Timeout = 20000;
            request.ReadWriteTimeout = 30000;
            return request;
        }

        static void Look()
        {
            string json;
            var request = Ask(Feed);
            request.Accept = "application/vnd.github+json";
            using (var answer = request.GetResponse())
            using (var reader = new StreamReader(answer.GetResponseStream(), Encoding.UTF8)) json = reader.ReadToEnd();
            var release = (Dictionary<string, object>)new JavaScriptSerializer { MaxJsonLength = 8 << 20 }.DeserializeObject(json);
            Version = ((string)release["tag_name"]).TrimStart('v');
            if (!IsNewer(Version)) { Set(UpdateState.Latest); return; }
            if (Directory.Exists(Path.Combine(Paths.Root, ".git"))) { Set(UpdateState.GitOnly); return; }

            string name = "LibertyRebuilt-" + Version + ".zip";
            var asset = ((IEnumerable)release["assets"]).Cast<Dictionary<string, object>>().FirstOrDefault(a => (string)a["name"] == name);
            object digest;
            if (asset == null || !asset.TryGetValue("digest", out digest) || !(digest is string)) throw new InvalidDataException(L.T("The release has no file for the launcher."));
            Set(UpdateState.Downloading);
            string zip = Path.Combine(Folder, "download.zip");
            Directory.CreateDirectory(Folder);
            using (var answer = Ask((string)asset["browser_download_url"]).GetResponse())
            using (var from = answer.GetResponseStream())
            using (var to = File.Create(zip)) from.CopyTo(to);
            using (var sha = SHA256.Create())
            using (var file = File.OpenRead(zip))
                if ("sha256:" + Hex(sha.ComputeHash(file)) != ((string)digest).ToLowerInvariant()) throw new InvalidDataException(L.T("The download is damaged."));
            Unpack(zip);
            File.Delete(zip);
            File.WriteAllText(Mark, Version);
            Set(UpdateState.Ready);
        }

        public static string Hex(byte[] data) { return BitConverter.ToString(data).Replace("-", "").ToLowerInvariant(); }

        static bool Belongs(string path)
        {
            if (RootFiles.Contains(path, StringComparer.OrdinalIgnoreCase)) return true;
            return Folders.Any(f => path.StartsWith(f, StringComparison.OrdinalIgnoreCase)) && !Made.Any(f => path.StartsWith(f, StringComparison.OrdinalIgnoreCase));
        }

        static void Unpack(string zip)
        {
            if (File.Exists(Mark)) File.Delete(Mark);
            if (Directory.Exists(New)) Directory.Delete(New, true);
            string inside = Path.GetFullPath(New) + "\\";
            using (var archive = ZipFile.OpenRead(zip))
                foreach (var entry in archive.Entries.Where(e => e.Name.Length > 0))
                {
                    string target = Path.GetFullPath(Path.Combine(New, entry.FullName));
                    if (!target.StartsWith(inside, StringComparison.OrdinalIgnoreCase) || !Belongs(target.Substring(inside.Length)))
                        throw new InvalidDataException(L.T("The archive contains a file that does not belong there: {0}", entry.FullName));
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    entry.ExtractToFile(target, true);
                }
            if (!File.Exists(Path.Combine(New, RootFiles[0]))) throw new InvalidDataException(L.T("The release has no file for the launcher."));
        }

        // ---- Install --------------------------------------------------------------------------------------------

        // A version that an earlier run has downloaded.
        public static bool Waiting()
        {
            try
            {
                if (!File.Exists(Mark) || Directory.Exists(Path.Combine(Paths.Root, ".git"))) return false;
                Version = File.ReadAllText(Mark).Trim();
                if (!IsNewer(Version) || !File.Exists(Path.Combine(New, RootFiles[0]))) { File.Delete(Mark); return false; }
                State = UpdateState.Ready;
                return true;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        static IEnumerable<string> FilesOf(string root)
        {
            foreach (string f in RootFiles) if (File.Exists(Path.Combine(root, f))) yield return f;
            foreach (string folder in Folders)
            {
                string full = Path.Combine(root, folder);
                if (!Directory.Exists(full)) continue;
                foreach (string f in Directory.GetFiles(full, "*", SearchOption.AllDirectories))
                {
                    string path = f.Substring(root.Length + 1);
                    if (Belongs(path)) yield return path;
                }
            }
        }

        static void Move(string path, string from, string to)
        {
            string target = Path.Combine(to, path);
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            File.Move(Path.Combine(from, path), target);
        }

        // Puts the new files in place and keeps the replaced ones in update\previous. All or nothing: after an error the
        // files go back. The running program can be renamed, Windows only forbids to overwrite it.
        public static bool Apply()
        {
            var away = new List<string>();
            var placed = new List<string>();
            try
            {
                File.Delete(Mark);
                if (Directory.Exists(Previous)) Directory.Delete(Previous, true);
                // The program itself comes last: whatever happens before that, there is a launcher to start.
                string program = RootFiles[0];
                foreach (string path in FilesOf(Paths.Root).Where(p => p != program).ToList()) { Move(path, Paths.Root, Previous); away.Add(path); }
                foreach (string path in FilesOf(New).Where(p => p != program).ToList()) { Move(path, New, Paths.Root); placed.Add(path); }
                if (File.Exists(Path.Combine(Paths.Root, program))) { Move(program, Paths.Root, Previous); away.Add(program); }
                Move(program, New, Paths.Root);
                return true;
            }
            catch (Exception e)
            {
                foreach (string path in placed) try { File.Delete(Path.Combine(Paths.Root, path)); } catch (Exception) { }
                foreach (string path in away) try { Move(path, Previous, Paths.Root); } catch (Exception) { }
                Set(UpdateState.Failed, L.T("The update could not be installed, the previous version stays: {0}", e.Message));
                return false;
            }
        }

        // ---- Does the built game still match the project? --------------------------------------------------------

        public static string ProjectHash()
        {
            using (var sha = SHA256.Create())
            {
                foreach (string path in FilesOf(Paths.Root).Where(p => p.StartsWith("project\\", StringComparison.OrdinalIgnoreCase)).OrderBy(p => p.ToLowerInvariant(), StringComparer.Ordinal))
                {
                    byte[] name = Encoding.UTF8.GetBytes(path.ToLowerInvariant() + "\n");
                    sha.TransformBlock(name, 0, name.Length, null, 0);
                    // Without CR: git and an archive may disagree on the line ends.
                    byte[] data = File.ReadAllBytes(Path.Combine(Paths.Root, path)).Where(b => b != 13).ToArray();
                    sha.TransformBlock(data, 0, data.Length, null, 0);
                }
                sha.TransformFinalBlock(new byte[0], 0, 0);
                return Hex(sha.Hash);
            }
        }
    }
}
