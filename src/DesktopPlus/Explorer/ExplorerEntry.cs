using ManagedShell.ShellFolders;

namespace DesktopPlus.Explorer;

internal enum SortColumn { Name, Modified, Type, Size }

internal sealed class ExplorerEntry
{
    // Extensions whose icon differs per file; everything else shares one icon per extension.
    private static readonly HashSet<string> OwnIcon = new(StringComparer.OrdinalIgnoreCase) { ".exe", ".lnk", ".ico", ".url", ".msi" };
    private static readonly Dictionary<string, ShellItem?> ItemCache = new(StringComparer.OrdinalIgnoreCase);

    public required string Name { get; init; }
    public required string FullPath { get; init; }
    public bool IsFolder { get; init; }
    public bool IsDrive { get; init; }

    /// <summary>A folder with its own look (Documents, Pictures...) that needs its own icon.</summary>
    public bool CustomIcon { get; init; }

    public long Size { get; init; }
    public DateTime Modified { get; init; }
    public string TypeName { get; init; } = "";
    public string SizeText { get; init; } = "";

    public string ModifiedText => IsDrive || Modified == default ? "" : Modified.ToString("g");

    /// <summary>The shell item the row's icon binds to (Item.LargeIcon). Fetched when the row first scrolls into view.</summary>
    public ShellItem? Item => ItemOf(FullPath, IsFolder, IsDrive || CustomIcon);

    public static ShellItem? ItemOf(string path, bool isFolder, bool ownIcon)
    {
        string ext = Path.GetExtension(path);
        ownIcon |= !isFolder && (ext.Length == 0 || OwnIcon.Contains(ext));
        string key = ownIcon ? path : isFolder ? "<folder>" : ext;
        if (!ItemCache.TryGetValue(key, out ShellItem? item))
        {
            try
            {
                item = new ShellItem(path);
            }
            catch (Exception ex)
            {
                Log.Error($"Icon for '{path}'", ex);
            }

            ItemCache[key] = item;
        }

        return item;
    }

    public static IComparer<ExplorerEntry> Order(SortColumn column, bool descending) => Comparer<ExplorerEntry>.Create((a, b) =>
    {
        if (a.IsFolder != b.IsFolder)
        {
            return a.IsFolder ? -1 : 1;
        }

        int result = column switch
        {
            SortColumn.Modified => a.Modified.CompareTo(b.Modified),
            SortColumn.Type => NaturalComparer.Instance.Compare(a.TypeName, b.TypeName),
            SortColumn.Size => a.Size.CompareTo(b.Size),
            _ => 0,
        };

        if (result == 0)
        {
            // Ties (and Name itself) fall back to name, always ascending so equal rows keep a stable order.
            int byName = NaturalComparer.Instance.Compare(a.Name, b.Name);
            return column == SortColumn.Name && descending ? -byName : byName;
        }

        return descending ? -result : result;
    });

    /// <summary>Lists one folder. Hidden and system entries are skipped unless asked for, like Explorer. Throws on access errors.</summary>
    public static List<ExplorerEntry> List(string folder, bool showHidden, CancellationToken cancel)
    {
        var entries = new List<ExplorerEntry>();
        var options = new EnumerationOptions
        {
            IgnoreInaccessible = true,
            AttributesToSkip = showHidden ? 0 : FileAttributes.Hidden | FileAttributes.System,
        };

        foreach (FileSystemInfo info in new DirectoryInfo(folder).EnumerateFileSystemInfos("*", options))
        {
            cancel.ThrowIfCancellationRequested();
            bool isFolder = info.Attributes.HasFlag(FileAttributes.Directory);
            string ext = isFolder ? "" : info.Extension.TrimStart('.').ToUpperInvariant();
            long size = isFolder ? 0 : (info as FileInfo)?.Length ?? 0;
            entries.Add(new ExplorerEntry
            {
                Name = info.Name,
                FullPath = info.FullName,
                IsFolder = isFolder,
                CustomIcon = isFolder && (info.Attributes & (FileAttributes.ReadOnly | FileAttributes.System)) != 0,
                Size = size,
                Modified = info.LastWriteTime,
                TypeName = isFolder ? "File folder" : ext.Length == 0 ? "File" : $"{ext} file",
                SizeText = isFolder ? "" : ExplorerPath.FormatSize(size),
            });
        }

        return entries;
    }

    /// <summary>The "This PC" page. DriveInfo.IsReady can block on network and optical drives, so call this off the UI thread.</summary>
    public static List<ExplorerEntry> Drives(CancellationToken cancel)
    {
        var entries = new List<ExplorerEntry>();
        foreach (DriveInfo drive in DriveInfo.GetDrives())
        {
            cancel.ThrowIfCancellationRequested();
            string label = "", size = "";
            long total = 0;
            try
            {
                if (drive.IsReady)
                {
                    label = drive.VolumeLabel;
                    total = drive.TotalSize;
                    size = $"{ExplorerPath.FormatSize(drive.AvailableFreeSpace)} free of {ExplorerPath.FormatSize(total)}";
                }
            }
            catch (IOException)
            {
            }

            string letter = drive.Name.TrimEnd('\\');
            entries.Add(new ExplorerEntry
            {
                Name = string.IsNullOrEmpty(label) ? $"{DriveKind(drive.DriveType)} ({letter})" : $"{label} ({letter})",
                FullPath = drive.Name,
                IsFolder = true,
                IsDrive = true,
                Size = total,
                TypeName = DriveKind(drive.DriveType),
                SizeText = size,
            });
        }

        return entries;
    }

    private static string DriveKind(DriveType type) => type switch
    {
        DriveType.Removable => "Removable disk",
        DriveType.Network => "Network drive",
        DriveType.CDRom => "Disc drive",
        _ => "Local disk",
    };
}
