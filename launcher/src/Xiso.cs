using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace LibertyRebuilt
{
    // Reader for the XDVDFS file system of an Xbox 360 disc image (full disc or game partition only).
    public sealed class XisoEntry
    {
        public string Path;
        public long Offset;
        public long Size;
    }

    public sealed class XisoImage : IDisposable
    {
        const int SectorSize = 2048;
        static readonly long[] PartitionOffsets = { 0L, 0xFD90000L, 0x2080000L, 0x18300000L, 0x89D80000L };
        static readonly byte[] Magic = Encoding.ASCII.GetBytes("MICROSOFT*XBOX*MEDIA");

        readonly FileStream stream;
        public long PartitionOffset { get; private set; }
        public List<XisoEntry> Files { get; private set; }

        public XisoImage(string path)
        {
            stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20);
            try { Load(); }
            catch { stream.Dispose(); throw; }
        }

        void Load()
        {
            Files = new List<XisoEntry>();
            PartitionOffset = -1;
            foreach (long offset in PartitionOffsets)
            {
                if (offset + 33 * SectorSize > stream.Length) continue;
                byte[] head = ReadAt(offset + 32 * SectorSize, 28);
                bool same = true;
                for (int i = 0; i < Magic.Length; i++) if (head[i] != Magic[i]) { same = false; break; }
                if (!same) continue;
                PartitionOffset = offset;
                uint rootSector = BitConverter.ToUInt32(head, 20);
                uint rootSize = BitConverter.ToUInt32(head, 24);
                ReadDirectory(rootSector, rootSize, "", 0);
                return;
            }
            throw new InvalidDataException(L.T("This is not an Xbox 360 disc image: there is no XDVDFS file system."));
        }

        byte[] ReadAt(long offset, int count)
        {
            byte[] buffer = new byte[count];
            stream.Position = offset;
            int done = 0;
            while (done < count)
            {
                int n = stream.Read(buffer, done, count - done);
                if (n <= 0) throw new EndOfStreamException(L.T("The image ends too early."));
                done += n;
            }
            return buffer;
        }

        void ReadDirectory(uint sector, uint size, string prefix, int depth)
        {
            if (size == 0) return;
            if (depth > 32 || size > 64 * 1024 * 1024) throw new InvalidDataException(L.T("The image has a damaged folder."));
            byte[] table = ReadAt(PartitionOffset + (long)sector * SectorSize, (int)size);
            var visited = new HashSet<int>();
            var pending = new Stack<int>();
            pending.Push(0);
            while (pending.Count > 0)
            {
                int at = pending.Pop();
                if (at + 14 > table.Length || !visited.Add(at)) continue;
                int left = BitConverter.ToUInt16(table, at);
                int right = BitConverter.ToUInt16(table, at + 2);
                if (left == 0xFFFF) continue;
                uint fileSector = BitConverter.ToUInt32(table, at + 4);
                uint fileSize = BitConverter.ToUInt32(table, at + 8);
                byte attributes = table[at + 12];
                int nameLength = table[at + 13];
                if (nameLength == 0 || at + 14 + nameLength > table.Length) continue;
                string name = Encoding.GetEncoding(1252).GetString(table, at + 14, nameLength);
                if (name == "." || name == ".." || name.IndexOfAny(new[] { '/', '\\', ':' }) >= 0)
                    throw new InvalidDataException(L.T("The image has a file with a forbidden name: {0}", name));
                if (left != 0) pending.Push(left * 4);
                if (right != 0) pending.Push(right * 4);
                string full = prefix.Length == 0 ? name : prefix + "\\" + name;
                if ((attributes & 0x10) != 0) ReadDirectory(fileSector, fileSize, full, depth + 1);
                else Files.Add(new XisoEntry { Path = full, Offset = PartitionOffset + (long)fileSector * SectorSize, Size = fileSize });
            }
        }

        public XisoEntry Find(string path)
        {
            foreach (var file in Files)
                if (string.Equals(file.Path, path, StringComparison.OrdinalIgnoreCase)) return file;
            return null;
        }

        public byte[] ReadFile(XisoEntry entry, int max)
        {
            return ReadAt(entry.Offset, (int)Math.Min(entry.Size, max));
        }

        // progress(bytesDone, bytesTotal, currentFile); return false from it to cancel. replace: also write files that are
        // there already with the same size.
        public void ExtractAll(string target, bool replace, Func<long, long, string, bool> progress)
        {
            long total = 0, done = 0;
            foreach (var file in Files) total += file.Size;
            byte[] buffer = new byte[4 << 20];
            var ordered = new List<XisoEntry>(Files);
            ordered.Sort((a, b) => a.Offset.CompareTo(b.Offset));
            foreach (var file in ordered)
            {
                string output = System.IO.Path.Combine(target, file.Path);
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(output));
                if (!replace && File.Exists(output) && new FileInfo(output).Length == file.Size) { done += file.Size; continue; }
                string partial = output + ".part";
                using (var writer = new FileStream(partial, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20))
                {
                    stream.Position = file.Offset;
                    long left = file.Size;
                    while (left > 0)
                    {
                        int n = stream.Read(buffer, 0, (int)Math.Min(buffer.Length, left));
                        if (n <= 0) throw new EndOfStreamException(L.T("The image ends inside the file {0}", file.Path));
                        writer.Write(buffer, 0, n);
                        left -= n;
                        done += n;
                        if (progress != null && !progress(done, total, file.Path)) throw new OperationCanceledException();
                    }
                }
                if (File.Exists(output)) File.Delete(output);
                File.Move(partial, output);
            }
        }

        public void Dispose() { stream.Dispose(); }
    }
}
