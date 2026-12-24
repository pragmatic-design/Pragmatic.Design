using System.Runtime.InteropServices;

namespace Pragmatic.Imaging.Codecs.Fonts;

/// <summary>
///     The fonts a render can use: the ones installed on this machine, found without fontconfig (the
///     font folders of Windows, Linux and macOS are scanned once, and each file's table directory, names
///     and weight are read, nothing more), followed by any faces the caller carries. A face is loaded in
///     full only when a document uses it.
/// </summary>
/// <remarks>
///     Collections (<c>.ttc</c>) are skipped. A font with CFF outlines is listed with <see cref="FontFace.HasTrueTypeOutlines" />
///     true when its <c>CFF </c> table is there: the name stayed from before the PDF spike embedded CFF fonts, and means "has
///     outlines the engine draws". The fonts the library itself carries are
///     <see cref="PackagedFonts" />: a caller who wants them adds them through <see cref="Scan" /> or <see cref="With" />.
/// </remarks>
internal sealed class SystemFontCollection
{
    private static readonly Lazy<SystemFontCollection> Shared = new(() => Scan(DefaultDirectories()));

    private readonly List<FontFace> _faces;
    private readonly Dictionary<string, List<FontFace>> _byFamily = new(StringComparer.OrdinalIgnoreCase);

    private SystemFontCollection(List<FontFace> faces)
    {
        _faces = faces;
        foreach (var face in faces)
        {
            if (!_byFamily.TryGetValue(face.Family, out var list))
                _byFamily[face.Family] = list = [];
            list.Add(face);
        }
    }

    /// <summary>The machine's fonts, scanned once per process.</summary>
    public static SystemFontCollection Current => Shared.Value;

    public IReadOnlyList<FontFace> Faces => _faces;

    /// <summary>The folders the operating system keeps fonts in.</summary>
    public static IEnumerable<string> DefaultDirectories()
    {
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Fonts");
            yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "Windows", "Fonts");
        }
        else if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
        {
            yield return "/System/Library/Fonts";
            yield return "/Library/Fonts";
            yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Fonts");
        }
        else
        {
            yield return "/usr/share/fonts";
            yield return "/usr/local/share/fonts";
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            yield return Path.Combine(home, ".fonts");
            yield return Path.Combine(home, ".local", "share", "fonts");
        }
    }

    /// <summary>Scans the given folders, recursively, for <c>.ttf</c> and <c>.otf</c> files it can read, then adds <paramref name="packaged" /> after them.</summary>
    public static SystemFontCollection Scan(IEnumerable<string> directories, IReadOnlyList<FontFace>? packaged = null)
    {
        var faces = new List<FontFace>();
        foreach (var directory in directories)
        {
            if (!Directory.Exists(directory))
                continue;
            IEnumerable<string> files;
            try
            {
                files = Directory.EnumerateFiles(directory, "*.*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true });
            }
            catch (IOException)
            {
                continue;
            }

            foreach (var file in files)
            {
                var extension = Path.GetExtension(file);
                if (!extension.Equals(".ttf", StringComparison.OrdinalIgnoreCase) && !extension.Equals(".otf", StringComparison.OrdinalIgnoreCase))
                    continue;
                var face = TryDescribe(file);
                if (face is not null)
                    faces.Add(face);
            }
        }

        if (packaged is not null)
            faces.AddRange(packaged);
        return new SystemFontCollection(faces);
    }

    /// <summary>This collection's faces with <paramref name="faces" /> before them, without scanning the folders again.</summary>
    public SystemFontCollection With(IReadOnlyList<FontFace> faces) => new([.. faces, .. _faces]);

    /// <summary>
    ///     The face of a family closest to a weight and slant, or null when the collection lacks the
    ///     family. Only faces with TrueType outlines are candidates; <paramref name="source" /> narrows
    ///     them to the machine's own or to the packaged ones.
    /// </summary>
    public FontFace? Find(string family, int weight = 400, bool italic = false, FontSource source = FontSource.Any)
    {
        if (!_byFamily.TryGetValue(family.Trim(), out var candidates))
            return null;

        FontFace? best = null;
        var bestScore = int.MaxValue;
        foreach (var face in candidates)
        {
            if (!face.HasTrueTypeOutlines)
                continue;
            if (source == FontSource.System && face.IsPackaged || source == FontSource.Packaged && !face.IsPackaged)
                continue;
            var score = Math.Abs(face.Weight - weight) + (face.Italic == italic ? 0 : 1000);
            if (score < bestScore)
            {
                best = face;
                bestScore = score;
            }
        }

        return best;
    }

    /// <summary>Reads only the table directory and the <c>name</c>, <c>OS/2</c> and <c>head</c> tables of a file.</summary>
    private static FontFace? TryDescribe(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1, FileOptions.RandomAccess);
            Span<byte> header = stackalloc byte[12];
            if (stream.Read(header) < 12)
                return null;
            var tag = BigEndian.U32(header, 0);
            if (tag is not (0x00010000 or 0x74727565 or 0x4F54544F))
                return null; // a collection or not a font
            var isCff = tag == 0x4F54544F;
            var count = BigEndian.U16(header, 4);
            var directory = new byte[count * 16];
            if (stream.Read(directory) < directory.Length)
                return null;

            // A small file holding just the tables the description needs, laid out as a font.
            var wanted = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
            var hasGlyf = false;
            var hasCff = false;
            for (var i = 0; i < count; i++)
            {
                var record = i * 16;
                var name = BigEndian.Tag(directory, record);
                if (name == "glyf")
                    hasGlyf = true;
                if (name == "CFF ")
                    hasCff = true;
                if (name is not ("name" or "OS/2" or "head" or "hhea" or "maxp" or "hmtx"))
                    continue;
                var offset = BigEndian.U32(directory, record + 8);
                var length = BigEndian.U32(directory, record + 12);
                if (length > 1 << 24)
                    return null;
                var data = new byte[length];
                stream.Seek(offset, SeekOrigin.Begin);
                if (stream.Read(data) < data.Length)
                    return null;
                wanted[name] = data;
            }

            if (!wanted.ContainsKey("name") || !wanted.ContainsKey("head") || !wanted.ContainsKey("hhea") || !wanted.ContainsKey("maxp") || !wanted.ContainsKey("hmtx"))
                return null;

            var font = TrueTypeFont.Parse(AssembleMinimal(wanted));
            return new FontFace(path, font.FamilyName, font.SubfamilyName, font.WeightClass, font.IsItalic, isCff ? hasCff : hasGlyf);
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
        catch (FontFormatException)
        {
            return null;
        }
        catch (ArgumentOutOfRangeException)
        {
            return null; // a table shorter than its format promises
        }
    }

    private static byte[] AssembleMinimal(SortedDictionary<string, byte[]> tables)
    {
        var directoryLength = 12 + tables.Count * 16;
        var total = directoryLength;
        foreach (var table in tables.Values)
            total += (table.Length + 3) & ~3;
        var file = new byte[total];
        BigEndian.WriteU32(file, 0, 0x00010000);
        BigEndian.WriteU16(file, 4, (ushort)tables.Count);
        var record = 12;
        var offset = directoryLength;
        foreach (var (tag, data) in tables)
        {
            for (var i = 0; i < 4; i++)
                file[record + i] = (byte)tag[i];
            BigEndian.WriteU32(file, record + 8, (uint)offset);
            BigEndian.WriteU32(file, record + 12, (uint)data.Length);
            data.CopyTo(file, offset);
            record += 16;
            offset += (data.Length + 3) & ~3;
        }

        return file;
    }
}
