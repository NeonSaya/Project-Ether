using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using static OsuVR.PlayerArchiveJson;

namespace OsuVR
{
    internal sealed partial class PlayerArchive
    {
        private const int Version = 1;
        private const int FileLimit = 8 * 1024 * 1024;
        private const int SettingsLimit = 128 * 1024;
        private const int ManifestLimit = 4 * 1024 * 1024;
        private const int PayloadLimit = 64 * 1024 * 1024;
        private const int FileCountLimit = 10_000;
        private const string ArchiveFormat = "ProjectEther.PlayerArchive";
        private const string JournalFormat = "ProjectEther.PlayerArchiveRecovery";
        private const string ManifestName = "manifest.json";
        private const string SettingsName = "settings.json";

        private sealed class Package
        {
            internal readonly Dictionary<string, byte[]> Files = new Dictionary<string, byte[]>(
                StringComparer.Ordinal
            );
            internal DateTime CreatedUtc = DateTime.UtcNow;
            internal string Fingerprint;
            internal string AutomaticBackupName;
            internal bool HadScoreDirectory;
            internal bool IsRescue;
        }

        private static Package OpenPackage(string path, bool journal, bool fingerprint)
        {
            CheckAncestors(Path.GetDirectoryName(path));
            Exists(path, false);
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            int maxPayload = journal ? 2 * PayloadLimit : PayloadLimit;
            int maxFiles = journal ? 2 * FileCountLimit : FileCountLimit;
            if (stream.Length > maxPayload + ManifestLimit + 8 * 1024 * 1024)
                throw new InvalidDataException("ZIP 超出大小限制");

            // 先核对目录大小与条目数，避免 ZipArchive 为超量条目分配对象。
            var checksums = ReadZipDirectory(stream, maxFiles + 1);
            using var zip = new ZipArchive(stream, ZipArchiveMode.Read, true);
            byte[] manifestBytes = ReadZipEntry(
                zip.GetEntry(ManifestName),
                checksums,
                ManifestLimit
            );
            var manifest = Read(manifestBytes);
            if (String(manifest.Field("format")) != (journal ? JournalFormat : ArchiveFormat))
                throw new InvalidDataException("ZIP 类型未知");
            long version = Integer(manifest.Field("version"));
            if (version > Version)
                throw Failure(Error.UnsupportedVersion, "备份由较新版本创建");
            if (version != Version)
                throw new InvalidDataException("备份版本无效");
            bool rescue = journal && manifest.ContainsKey("rescue");
            if (rescue)
            {
                manifest.Fields(
                    "format",
                    "version",
                    "createdUtcTicks",
                    "files",
                    "automaticBackup",
                    "hadScoreDirectory",
                    "rescue"
                );
                if (!(manifest.Field("rescue") is true))
                    throw new InvalidDataException("救援日志标记无效");
            }
            else if (journal)
                manifest.Fields(
                    "format",
                    "version",
                    "createdUtcTicks",
                    "files",
                    "automaticBackup",
                    "hadScoreDirectory"
                );
            else
                manifest.Fields("format", "version", "createdUtcTicks", "files");
            long ticks = Integer(manifest.Field("createdUtcTicks"));
            if (ticks <= 0 || ticks > DateTime.MaxValue.Ticks)
                throw new InvalidDataException("备份时间无效");
            var package = new Package
            {
                CreatedUtc = new DateTime(ticks, DateTimeKind.Utc),
                IsRescue = rescue,
            };
            if (journal)
            {
                package.AutomaticBackupName = String(manifest.Field("automaticBackup"));
                if (
                    !(rescue ? EmergencyName : BackupName).IsMatch(package.AutomaticBackupName)
                    || !(manifest.Field("hadScoreDirectory") is bool hadScoreDirectory)
                )
                    throw new InvalidDataException("恢复日志信息无效");
                package.HadScoreDirectory = hadScoreDirectory;
            }

            var files = Array(manifest.Field("files"));
            if (
                files.Count == 0
                || files.Count > maxFiles
                || files.Count + 1 != checksums.Count
                || zip.Entries.Count != checksums.Count
            )
                throw new InvalidDataException("ZIP 条目数量不符");
            long total = 0;
            foreach (object descriptor in files)
            {
                var item = Object(descriptor);
                item.Fields("name", "length", "sha256");
                string name = String(item.Field("name"));
                bool settings = name == SettingsName;
                if ((!settings && !OwnedPath(name, journal)) || package.Files.ContainsKey(name))
                    throw new InvalidDataException("ZIP 条目未知或重复");
                int limit = settings ? SettingsLimit : FileLimit;
                long length = Integer(item.Field("length"));
                total += length;
                if (length < 0 || length > limit || total > maxPayload)
                    throw new InvalidDataException("ZIP 内容超出大小限制");
                ZipArchiveEntry entry = zip.GetEntry(name);
                if (entry == null || entry.Length != length)
                    throw new InvalidDataException("ZIP 条目长度不符");
                byte[] bytes = ReadZipEntry(entry, checksums, limit);
                if (Digest(bytes) != String(item.Field("sha256")))
                    throw new InvalidDataException("ZIP 条目摘要不符");
                package.Files.Add(name, bytes);
            }
            if (!package.Files.TryGetValue(SettingsName, out byte[] settingsBytes))
                throw new InvalidDataException("ZIP 缺少设置快照");
            Read(settingsBytes);
            if (journal && !package.HadScoreDirectory && package.Files.Keys.Any(IsScorePath))
                throw new InvalidDataException("恢复日志内的成绩目录状态不符");

            if (fingerprint)
            {
                stream.Position = 0;
                using var sha = SHA256.Create();
                package.Fingerprint = Digest(manifestBytes) + Hex(sha.ComputeHash(stream));
            }
            return package;
        }

        private static void WritePackage(
            string path,
            Package package,
            bool journal,
            bool replace = false,
            Action beforePublish = null
        )
        {
            string scratch = Path.Combine(
                Path.GetDirectoryName(path),
                ".writing-" + Guid.NewGuid().ToString("N")
            );
            try
            {
                using (
                    var stream = new FileStream(
                        scratch,
                        FileMode.CreateNew,
                        FileAccess.Write,
                        FileShare.None
                    )
                )
                {
                    using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, true))
                    {
                        var manifest = new StringBuilder();
                        manifest.Append(
                            journal
                                ? "{\"format\":\"" + JournalFormat
                                : "{\"format\":\"" + ArchiveFormat
                        );
                        manifest.Append(
                            FormattableString.Invariant(
                                $"\",\"version\":{Version},\"createdUtcTicks\":{package.CreatedUtc.Ticks},\"files\":["
                            )
                        );
                        bool comma = false;
                        foreach (
                            var item in package.Files.OrderBy(
                                pair => pair.Key,
                                StringComparer.Ordinal
                            )
                        )
                        {
                            if (comma)
                                manifest.Append(',');
                            // 路径是固定白名单中的 ASCII 名称，摘要是十六进制。
                            manifest.Append(
                                FormattableString.Invariant(
                                    $"{{\"name\":\"{item.Key}\",\"length\":{item.Value.Length},\"sha256\":\"{Digest(item.Value)}\"}}"
                                )
                            );
                            WriteZipEntry(zip, item.Key, item.Value);
                            comma = true;
                        }
                        manifest.Append(']');
                        if (journal)
                        {
                            manifest.Append(",\"automaticBackup\":\"");
                            manifest.Append(package.AutomaticBackupName);
                            manifest.Append("\",\"hadScoreDirectory\":");
                            manifest.Append(package.HadScoreDirectory ? "true" : "false");
                            if (package.IsRescue)
                                manifest.Append(",\"rescue\":true");
                        }
                        manifest.Append('}');
                        WriteZipEntry(zip, ManifestName, Encode(manifest.ToString()));
                    }
                    stream.Flush(true);
                }
                beforePublish?.Invoke();
                PublishScratch(scratch, path, replace);
            }
            finally
            {
                TryDeleteScratch(scratch);
            }
        }

        private static void PublishScratch(string scratch, string path, bool replace)
        {
            if (!replace)
            {
                File.Move(scratch, path);
                return;
            }

            // 活动日志必须连续存在。平台不支持原子替换时保留原日志并报告失败。
            if (!Exists(path, false))
                throw new IOException("活动日志已消失");
            File.Replace(scratch, path, null);
        }

        private static void WriteZipEntry(ZipArchive zip, string name, byte[] bytes)
        {
            using var entry = zip.CreateEntry(name, CompressionLevel.Optimal).Open();
            entry.Write(bytes, 0, bytes.Length);
        }

        private static byte[] ReadZipEntry(
            ZipArchiveEntry entry,
            Dictionary<string, uint> checksums,
            int limit
        )
        {
            if (
                entry == null
                || entry.Length < 0
                || entry.Length > limit
                || !checksums.TryGetValue(entry.FullName, out uint expected)
            )
                throw new InvalidDataException("缺少 ZIP 条目或长度超限");
            using var source = entry.Open();
            byte[] bytes = ReadExactly(source, (int)entry.Length);
            if (Crc(bytes) != expected)
                throw new InvalidDataException("ZIP 条目 CRC 无效");
            return bytes;
        }

        private static byte[] ReadExactly(Stream stream, int length)
        {
            var bytes = new byte[length];
            int offset = 0;
            while (offset < length)
            {
                int count = stream.Read(bytes, offset, length - offset);
                if (count == 0)
                    throw new InvalidDataException("文件提前结束");
                offset += count;
            }
            if (stream.ReadByte() != -1)
                throw new InvalidDataException("文件超出声明长度");
            return bytes;
        }

        private static Dictionary<string, uint> ReadZipDirectory(Stream stream, int maxEntries)
        {
            const uint endSignature = 0x06054b50;
            const uint directorySignature = 0x02014b50;
            using var reader = new BinaryReader(stream, Encoding.ASCII, true);
            if (stream.Length < 22)
                throw new InvalidDataException("ZIP 缺少目录");
            // 此格式由应用生成，不使用 ZIP64、多盘或注释。
            long end = stream.Length - 22;
            stream.Position = end;
            if (reader.ReadUInt32() != endSignature || reader.ReadUInt32() != 0)
                throw new InvalidDataException("ZIP 目录无效");
            int count = reader.ReadUInt16();
            if (count == 0 || count > maxEntries || reader.ReadUInt16() != count)
                throw new InvalidDataException("ZIP 条目数量无效");
            long size = reader.ReadUInt32();
            long start = reader.ReadUInt32();
            if (start + size != end || reader.ReadUInt16() != 0)
                throw new InvalidDataException("ZIP 目录边界无效");
            var entries = new Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase);
            var ranges = new List<(long Start, long End)>(count);
            stream.Position = start;
            for (int i = 0; i < count; i++)
            {
                if (end - stream.Position < 46 || reader.ReadUInt32() != directorySignature)
                    throw new InvalidDataException("ZIP 目录条目截断");
                stream.Position += 4;
                int flags = reader.ReadUInt16();
                int compression = reader.ReadUInt16();
                if ((flags & ~0x800) != 0 || (compression != 0 && compression != 8))
                    throw new InvalidDataException("ZIP 压缩标记无效");
                stream.Position += 4;
                uint crc = reader.ReadUInt32();
                uint compressed = reader.ReadUInt32();
                uint uncompressed = reader.ReadUInt32();
                int nameLength = reader.ReadUInt16();
                int extraLength = reader.ReadUInt16();
                int commentLength = reader.ReadUInt16();
                if (reader.ReadUInt16() != 0)
                    throw new InvalidDataException("ZIP 条目盘号无效");
                stream.Position += 2;
                uint attributes = reader.ReadUInt32();
                long local = reader.ReadUInt32();
                uint unixKind = (attributes >> 16) & 0xF000;
                if (
                    (unixKind != 0 && unixKind != 0x8000)
                    || (
                        attributes
                        & ((uint)FileAttributes.ReparsePoint | (uint)FileAttributes.Directory)
                    ) != 0
                    || nameLength == 0
                    || nameLength > 100
                    || extraLength != 0
                    || commentLength != 0
                    || end - stream.Position < nameLength
                    || local > start - 30 - nameLength - compressed
                )
                    throw new InvalidDataException("ZIP 含外链或条目边界无效");
                byte[] name = reader.ReadBytes(nameLength);
                string entry = Encoding.ASCII.GetString(name);
                if (entry != ManifestName && entry != SettingsName && !OwnedPath(entry, true))
                    throw new InvalidDataException("ZIP 路径不在白名单内");
                if (!entries.TryAdd(entry, crc))
                    throw new InvalidDataException("ZIP 路径重复");
                ranges.Add((local, local + 30 + nameLength + compressed));

                long next = stream.Position;
                stream.Position = local;
                if (reader.ReadUInt32() != 0x04034b50)
                    throw new InvalidDataException("ZIP 条目头无效");
                stream.Position += 2;
                if (reader.ReadUInt16() != flags || reader.ReadUInt16() != compression)
                    throw new InvalidDataException("ZIP 条目标记不符");
                stream.Position += 4;
                if (
                    reader.ReadUInt32() != crc
                    || reader.ReadUInt32() != compressed
                    || reader.ReadUInt32() != uncompressed
                    || reader.ReadUInt16() != nameLength
                    || reader.ReadUInt16() != 0
                    || !name.AsSpan().SequenceEqual(reader.ReadBytes(nameLength))
                )
                    throw new InvalidDataException("ZIP 条目头与目录不符");
                stream.Position = next;
            }
            if (stream.Position != end)
                throw new InvalidDataException("ZIP 目录含额外数据");
            ranges.Sort((left, right) => left.Start.CompareTo(right.Start));
            long nextEntry = 0;
            foreach (var range in ranges)
            {
                if (range.Start != nextEntry)
                    throw new InvalidDataException("ZIP 条目重叠或有未声明数据");
                nextEntry = range.End;
            }
            if (nextEntry != start)
                throw new InvalidDataException("ZIP 条目区域含额外数据");
            return entries;
        }

        private static uint[] BuildCrcTable()
        {
            var table = new uint[256];
            for (uint i = 0; i < table.Length; i++)
            {
                uint crc = i;
                for (int bit = 0; bit < 8; bit++)
                    crc = (crc >> 1) ^ ((crc & 1) == 0 ? 0 : 0xedb88320u);
                table[i] = crc;
            }
            return table;
        }

        private static readonly uint[] CrcTable = BuildCrcTable();

        private static uint Crc(byte[] bytes)
        {
            uint crc = uint.MaxValue;
            foreach (byte value in bytes)
                crc = (crc >> 8) ^ CrcTable[(byte)(crc ^ value)];
            return ~crc;
        }

        private static string Digest(byte[] bytes)
        {
            using var sha = SHA256.Create();
            return Hex(sha.ComputeHash(bytes));
        }

        private static string Hex(byte[] bytes) =>
            BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant();
    }
}
