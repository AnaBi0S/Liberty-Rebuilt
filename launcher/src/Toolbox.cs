using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;

namespace LibertyRebuilt
{
    public sealed class Package
    {
        public string Name, Url, Sha256, Folder;
        public long Size;
        public Func<bool> IsThere;
    }

    // The SDK and the build tools come from the releases of their own projects. Each archive has a fixed version and a
    // fixed checksum, so nothing else than the tested files can get in.
    public static class Toolbox
    {
        static readonly Package[] All =
        {
            new Package
            {
                Name = "LAR-RXSDK", Size = 12992255, Folder = Paths.Sdk, IsThere = () => Paths.RexGlue != null,
                Url = "https://github.com/mzzvxm/LAR-RXSDK/releases/download/sdk-f1ac211f20ba/lar-rxsdk-prebuilt-f1ac211f20ba-windows-x86_64-llvm-mingw-20261202.zip",
                Sha256 = "555805327629ae575e6ba1a08a1bd7e09e79e5a615f485aa3d27780238620123"
            },
            new Package
            {
                Name = "llvm-mingw", Size = 190692164, Folder = Path.Combine(Paths.Tools, "llvm-mingw-20261202"), IsThere = () => Paths.Clang != null && Paths.Python != null,
                Url = "https://github.com/mstorsjo/llvm-mingw/releases/download/20261202/llvm-mingw-20261202-ucrt-x86_64.zip",
                Sha256 = "89853ceeae5863c9e69b13576d0da910b586aff5b250a3a4c2951cd71b497158"
            },
            new Package
            {
                Name = "CMake", Size = 54400562, Folder = Path.Combine(Paths.Tools, "cmake-4.4.4"), IsThere = () => Paths.CMake != null,
                Url = "https://github.com/Kitware/CMake/releases/download/v4.4.4/cmake-4.4.4-windows-x86_64.zip",
                Sha256 = "bace36e94b31c68ab6fa295f26dfa11219e0701cf7c94b0284a7d1cb13dac536"
            },
            new Package
            {
                Name = "Ninja", Size = 291570, Folder = Path.Combine(Paths.Tools, "ninja-1.13.2"), IsThere = () => Paths.Ninja != null,
                Url = "https://github.com/ninja-build/ninja/releases/download/v1.13.2/ninja-win.zip",
                Sha256 = "07fc8261b42b20e71d1720b39068c2e14ffcee6396b76fb7a795fb460b78dc65"
            }
        };

        public static List<Package> Missing() { return All.Where(p => !p.IsThere()).ToList(); }

        // progress(part from 0 to 1, status); cancelled() is asked all the time.
        public static void Fetch(Action<double, string> progress, Func<bool> cancelled)
        {
            var missing = Missing();
            long total = missing.Sum(p => p.Size), before = 0;
            string scratch = Path.Combine(Paths.Tools, ".download");
            if (Directory.Exists(scratch)) Directory.Delete(scratch, true);
            if (missing.Count == 0) return;
            Directory.CreateDirectory(scratch);
            try
            {
                foreach (var package in missing)
                {
                    string zip = Path.Combine(scratch, "archive.zip"), unpacked = Path.Combine(scratch, "unpacked");
                    long start = before;
                    try
                    {
                        Download(package, zip, done => progress((double)(start + done) / total, L.T("Downloading {0}: {1} of {2}", package.Name, Installer.Human(done), Installer.Human(package.Size))), cancelled);
                    }
                    catch (System.Net.WebException e) { throw new IOException(L.T("Could not download {0}: {1}", package.Name, e.Message)); }
                    catch (IOException e) { throw new IOException(L.T("Could not download {0}: {1}", package.Name, e.Message)); }
                    progress((double)(start + package.Size) / total, L.T("Unpacking {0}", package.Name));
                    Unpack(zip, unpacked, cancelled);
                    Place(unpacked, package.Folder);
                    File.Delete(zip);
                    if (!package.IsThere()) throw new InvalidDataException(L.T("The archive of {0} has other files than expected.", package.Name));
                    before += package.Size;
                }
            }
            finally
            {
                try { Directory.Delete(scratch, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }

        static void Download(Package package, string file, Action<long> progress, Func<bool> cancelled)
        {
            using (var sha = SHA256.Create())
            {
                using (var answer = Updater.Ask(package.Url).GetResponse())
                using (var from = answer.GetResponseStream())
                using (var to = File.Create(file))
                {
                    var buffer = new byte[1 << 17];
                    var clock = System.Diagnostics.Stopwatch.StartNew();
                    long done = 0;
                    int n;
                    progress(0);
                    while ((n = from.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        if (cancelled()) throw new OperationCanceledException();
                        to.Write(buffer, 0, n);
                        sha.TransformBlock(buffer, 0, n, null, 0);
                        done += n;
                        if (clock.ElapsedMilliseconds > 200) { clock.Restart(); progress(done); }
                    }
                }
                sha.TransformFinalBlock(new byte[0], 0, 0);
                if (Updater.Hex(sha.Hash) != package.Sha256) throw new InvalidDataException(L.T("The download of {0} is damaged. Try again.", package.Name));
            }
        }

        static void Unpack(string zip, string folder, Func<bool> cancelled)
        {
            string inside = Path.GetFullPath(folder) + "\\";
            using (var archive = ZipFile.OpenRead(zip))
                foreach (var entry in archive.Entries.Where(e => e.Name.Length > 0))
                {
                    if (cancelled()) throw new OperationCanceledException();
                    string target = Path.GetFullPath(Path.Combine(folder, entry.FullName));
                    if (!target.StartsWith(inside, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException(L.T("The archive contains a file that does not belong there: {0}", entry.FullName));
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    entry.ExtractToFile(target, true);
                }
        }

        static void Place(string unpacked, string target)
        {
            // Some archives keep everything in one folder with the name of the version.
            string from = unpacked;
            var folders = Directory.GetDirectories(unpacked);
            if (folders.Length == 1 && Directory.GetFiles(unpacked).Length == 0) from = folders[0];
            // An incomplete folder with this name may hold something of the user, so it is only put aside.
            if (Directory.Exists(target)) Move(target, target + ".old-" + DateTime.Now.ToString("yyyyMMddHHmmss"));
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            Move(from, target);
            if (Directory.Exists(unpacked)) Directory.Delete(unpacked, true);
        }

        // An antivirus can hold new files for a moment.
        static void Move(string from, string to)
        {
            for (int attempt = 0; ; attempt++)
            {
                try { Directory.Move(from, to); return; }
                catch (IOException) { if (attempt == 20) throw; }
                catch (UnauthorizedAccessException) { if (attempt == 20) throw; }
                Thread.Sleep(500);
            }
        }
    }
}
