using Anno1800IslandTool.Core.Localization;
// Read-only RDA directory reader adapted from RDAExplorer (BSD-3-Clause).
// See ThirdParty/RDAExplorer-LICENSE.txt for copyright and attribution.
using System.Buffers.Binary;
using Anno1800IslandTool.Core.Performance;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace Anno1800IslandTool.Pipeline.Services;

/// <summary>One directory pass per game installation. Payloads are read by offset on demand.
/// Persisted offsets are invalidated by the size and timestamp of every archive.</summary>
public sealed class IndexedRdaArchive
{
    public sealed record Entry(string Name, long Offset, int StoredSize, int Size, uint Flags,
        long ResidentOffset = -1, int ResidentStoredSize = 0, int ResidentSize = 0);
    public IReadOnlyList<Entry> Entries { get; }
    public string FileName { get; }
    private readonly bool wide;
    private IndexedRdaArchive(string fileName, bool wide, Entry[] entries)
    { FileName = fileName; this.wide = wide; Entries = entries; }
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static string loadedSignature;
    private static IndexedRdaArchive[] loaded;
    private readonly record struct Location(int Archive, int Index);
    private static Dictionary<string, Location> latest;
    public static int DirectoryReads { get; private set; }

    private static void LoadGame(string[] archives, CancellationToken token)
    {
        var signature = RdaGameResources.Signature(archives);
        if (loaded is not null && loadedSignature == signature) return;

        var folder = Path.Combine(RdaGameResources.WorkspaceFolder, "rda-index", signature);
        Directory.CreateDirectory(folder);
        var next = new IndexedRdaArchive[archives.Length];
        for (int i = 0; i < archives.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            string file = archives[i];
            string cache = Path.Combine(folder, Path.GetFileName(file) + ".idx");
            if (File.Exists(cache))
            {
                try { next[i] = Load(file, cache); }
                catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException) { }
            }
            if (next[i] is null)
            {
                next[i] = Read(file, token);
                DirectoryReads++;
                next[i].Save(cache);
            }
        }
        loaded = next;
        loadedSignature = signature;
        latest = null;
    }

    public static async Task<string> ExtractGameAsync(string archive, string output, string filter, CancellationToken token)
    {
        await Gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            var archives = GameIslandCatalog.Archives(Path.GetDirectoryName(archive)!);
            LoadGame(archives, token);
            var index = Array.FindIndex(archives, file => string.Equals(Path.GetFullPath(file), Path.GetFullPath(archive), StringComparison.OrdinalIgnoreCase));
            if (index < 0) throw new FileNotFoundException(TextCatalog.T("RDA archive is not installed"), archive);
            int count = loaded[index].Extract(output, filter, token);
            return TextCatalog.F($"RDA index: {count} files; directory passes: {DirectoryReads}");
        }
        finally { Gate.Release(); }
    }

    internal static async Task ExtractLatestAsync(string[] archives, string output, string filter, IReadOnlyCollection<string> names,
        Action<int, int, string> report, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (names is { Count: 0 }) return;
        await Gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            await Task.Run(() => ExtractLatest(archives, output, filter, names, report, token), token).ConfigureAwait(false);
        }
        finally { Gate.Release(); }
    }

    private static Dictionary<string, Location> LatestFiles(CancellationToken token)
    {
        if (latest is not null) return latest;
        var overlay = new Dictionary<string, Location>(StringComparer.OrdinalIgnoreCase);
        for (int a = 0; a < loaded.Length; a++)
        {
            token.ThrowIfCancellationRequested();
            var entries = loaded[a].Entries;
            for (int i = 0; i < entries.Count; i++) overlay[entries[i].Name] = new(a, i);
        }
        return latest = overlay;
    }

    private static void ExtractLatest(string[] archives, string output, string filter, IReadOnlyCollection<string> names,
        Action<int, int, string> report, CancellationToken token)
    {
        report?.Invoke(0, archives.Length, Path.GetFileName(archives[0]));
        LoadGame(archives, token);
        var overlay = LatestFiles(token);
        // Select by logical name first, then collapse any aliases of the same target
        // path in archive update order before writing independent files in parallel.
        var destinations = new Dictionary<string, Location>(StringComparer.OrdinalIgnoreCase);
        void SelectFile(Location location)
        {
            var entry = loaded[location.Archive].Entries[location.Index];
            var path = GameIslandCatalog.SafePath(output, entry.Name);
            if (!destinations.TryGetValue(path, out var prior) || prior.Archive < location.Archive ||
                (prior.Archive == location.Archive && prior.Index < location.Index))
                destinations[path] = location;
        }
        if (names is not null)
        {
            foreach (var name in names)
            {
                token.ThrowIfCancellationRequested();
                if (overlay.TryGetValue(name, out var location)) SelectFile(location);
            }
        }
        else
        {
            var regex = new Regex(filter, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(5));
            foreach (var location in overlay.Values)
            {
                token.ThrowIfCancellationRequested();
                if (regex.IsMatch(loaded[location.Archive].Entries[location.Index].Name)) SelectFile(location);
            }
        }
        var groups = destinations.Values.ToLookup(p => p.Archive, p => p.Index);
        var options = new ParallelOptions
        {
            MaxDegreeOfParallelism = Math.Min(4, TerrainComputeScheduler.MaxDegreeOfParallelism),
            CancellationToken = token
        };
        int finished = 0;
        var progressLock = new object();
        Parallel.For(0, archives.Length, options, a =>
        {
            var index = loaded[a];
            if (groups.Contains(a))
                index.ExtractEntries(output, groups[a].Order().Select(i => index.Entries[i]), token);
            if (report is not null)
                lock (progressLock) report(++finished, archives.Length, Path.GetFileName(archives[a]));
        });
    }

    public static IndexedRdaArchive Read(string file, CancellationToken token = default)
    {
        using var stream = File.OpenRead(file);
        using var reader = new BinaryReader(stream);
        var prefix = reader.ReadBytes(2); stream.Position = 0;
        bool wide = prefix.Length == 2 && prefix[1] == (byte)'e';
        string magic = (wide ? Encoding.UTF8 : Encoding.Unicode).GetString(reader.ReadBytes(wide ? 18 : 36));
        if (magic != (wide ? "Resource File V2.2" : "Resource File V2.0")) throw new InvalidDataException(TextCatalog.T("Unsupported RDA header"));
        stream.Position += wide ? 766 : 1008;
        long UInt(BinaryReader r) => checked((long)(wide ? r.ReadUInt64() : r.ReadUInt32()));
        // End-of-chain uses UInt64.MaxValue; it is not a file offset.
        ulong next = wide ? reader.ReadUInt64() : reader.ReadUInt32();
        var entries = new List<Entry>(); var visited = new HashSet<ulong>();
        while (next < (ulong)stream.Length)
        {
            token.ThrowIfCancellationRequested();
            if (!visited.Add(next)) throw new InvalidDataException(TextCatalog.T("Cyclic RDA block chain"));
            long block = (long)next; stream.Position = block;
            uint flags = reader.ReadUInt32(), count = reader.ReadUInt32();
            long stored = UInt(reader), size = UInt(reader);
            next = wide ? reader.ReadUInt64() : reader.ReadUInt32();
            if ((flags & 8) != 0) continue;
            if (size != checked((long)count * (wide ? 560 : 540))) throw new InvalidDataException(TextCatalog.T("Invalid RDA directory size"));
            long directory = block - stored - ((flags & 4) != 0 ? (wide ? 16 : 8) : 0);
            byte[] bytes = Decode(ReadAt(stream, directory, checked((int)stored)), flags, checked((int)size), wide);
            long resident = -1; int residentStored = 0, residentSize = 0;
            if ((flags & 4) != 0)
            {
                stream.Position = directory + stored;
                residentStored = checked((int)UInt(reader)); residentSize = checked((int)UInt(reader));
                resident = directory - residentStored;
                if (resident < 0) throw new InvalidDataException(TextCatalog.T("Invalid resident block offset"));
            }
            using var data = new BinaryReader(new MemoryStream(bytes, false));
            for (int i = 0; i < count; i++)
            {
                string name = Encoding.Unicode.GetString(data.ReadBytes(520)).TrimEnd('\0').Replace('\\', '/');
                long offset = UInt(data); int compressed = checked((int)UInt(data)), length = checked((int)UInt(data));
                UInt(data); UInt(data);
                entries.Add(new(name, offset, compressed, length, flags, resident, residentStored, residentSize));
            }
        }
        return new(file, wide, entries.ToArray());
    }

    public int Extract(string output, string filter, CancellationToken token = default)
    {
        var regex = new Regex(filter, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(5));
        token.ThrowIfCancellationRequested();
        return ExtractEntries(output, Entries.Where(entry =>
        {
            token.ThrowIfCancellationRequested();
            return regex.IsMatch(entry.Name);
        }), token);
    }

    private int ExtractEntries(string output, IEnumerable<Entry> entries, CancellationToken token)
    {
        using var stream = File.OpenRead(FileName);
        var directories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long residentOffset = -1; byte[] resident = null;
        int count = 0;
        foreach (var entry in entries)
        {
            token.ThrowIfCancellationRequested();
            // Validate before reading or writing anything named by an archive.
            string destination = GameIslandCatalog.SafePath(output, entry.Name);
            ReadOnlySpan<byte> bytes;
            if (entry.ResidentOffset >= 0)
            {
                if (residentOffset != entry.ResidentOffset)
                {
                    resident = Decode(ReadAt(stream, entry.ResidentOffset, entry.ResidentStoredSize), entry.Flags, entry.ResidentSize, wide);
                    residentOffset = entry.ResidentOffset;
                }
                if (entry.Offset < 0 || entry.Offset > resident.LongLength - entry.Size) throw new InvalidDataException(TextCatalog.T("Invalid resident entry"));
                bytes = resident.AsSpan(checked((int)entry.Offset), entry.Size);
            }
            else bytes = Decode(ReadAt(stream, entry.Offset, entry.StoredSize), entry.Flags, entry.Size, wide);
            string directory = Path.GetDirectoryName(destination)!;
            if (directories.Add(directory)) Directory.CreateDirectory(directory);
            string temp = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".extracting");
            var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            try
            {
                using (file) file.Write(bytes);
                token.ThrowIfCancellationRequested();
                File.Move(temp, destination, true);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
            count++;
        }
        return count;
    }

    private static byte[] ReadAt(Stream stream, long offset, int count)
    {
        if (offset < 0 || count < 0 || offset > stream.Length - count) throw new InvalidDataException(TextCatalog.T("RDA entry outside archive"));
        stream.Position = offset; var bytes = new byte[count]; stream.ReadExactly(bytes); return bytes;
    }
    private static byte[] Decode(byte[] bytes, uint flags, int size, bool wide)
    {
        if ((flags & 2) != 0)
        {
            int seed = wide ? 0x71C71C71 : 0xA2C2A;
            for (int i = 0; i + 1 < bytes.Length; i += 2)
            {
                seed = unchecked(seed * 214013 + 2531011);
                ushort value = (ushort)(BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(i)) ^ ((seed >> 16) & 0x7fff));
                BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(i), value);
            }
        }
        if ((flags & 1) != 0)
        {
            using var z = new ZLibStream(new MemoryStream(bytes, false), CompressionMode.Decompress);
            var result = new byte[size]; z.ReadExactly(result);
            if (z.ReadByte() != -1) throw new InvalidDataException(TextCatalog.T("RDA size mismatch"));
            return result;
        }
        if (bytes.Length != size) throw new InvalidDataException(TextCatalog.T("RDA size mismatch"));
        return bytes;
    }
    private void Save(string path)
    {
        string temp = path + ".tmp";
        using (var writer = new BinaryWriter(new GZipStream(File.Create(temp), CompressionLevel.Fastest)))
        {
            writer.Write(1); writer.Write(wide); writer.Write(Entries.Count);
            foreach (var e in Entries)
            { writer.Write(e.Name); writer.Write(e.Offset); writer.Write(e.StoredSize); writer.Write(e.Size); writer.Write(e.Flags); writer.Write(e.ResidentOffset); writer.Write(e.ResidentStoredSize); writer.Write(e.ResidentSize); }
        }
        File.Move(temp, path, true);
    }
    private static IndexedRdaArchive Load(string file, string path)
    {
        using var reader = new BinaryReader(new GZipStream(File.OpenRead(path), CompressionMode.Decompress));
        if (reader.ReadInt32() != 1) throw new InvalidDataException(TextCatalog.T("RDA index version"));
        bool wide = reader.ReadBoolean(); int count = reader.ReadInt32();
        if (count < 0 || count > 10_000_000) throw new InvalidDataException(TextCatalog.T("RDA index count"));
        var entries = new Entry[count];
        for (int i = 0; i < count; i++) entries[i] = new(reader.ReadString(), reader.ReadInt64(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadUInt32(), reader.ReadInt64(), reader.ReadInt32(), reader.ReadInt32());
        return new(file, wide, entries);
    }
}
