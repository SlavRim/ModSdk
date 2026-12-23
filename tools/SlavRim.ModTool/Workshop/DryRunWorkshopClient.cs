namespace SlavRim.ModTool.Workshop;

/// <summary>Prints what would be sent to Steam without connecting to it.</summary>
public sealed class DryRunWorkshopClient : IWorkshopClient
{
    public (ulong PublishedFileId, bool NeedsLegalAgreement) CreateItem()
    {
        Console.WriteLine("[dry run] Would create a new Workshop item.");
        return (0, false);
    }

    public WorkshopResult SubmitUpdate(WorkshopUpdate update, IProgress<WorkshopProgress> progress)
    {
        var contentDirectory = update.ContentDirectory;
        var files = contentDirectory is null ? [] : Directory.EnumerateFiles(contentDirectory, "*", SearchOption.AllDirectories).ToList();
        var bytes = files.Sum(file => new FileInfo(file).Length);

        Console.WriteLine($"[dry run] Would update Workshop item {(update.PublishedFileId == 0 ? "(new)" : update.PublishedFileId)}:");
        Console.WriteLine($"  content:     {(contentDirectory is null ? "(unchanged)" : $"{files.Count} files, {bytes:N0} bytes")}");
        Console.WriteLine($"  preview:     {update.PreviewFile ?? "(unchanged)"}");
        Console.WriteLine($"  tags:        {(update.Tags is null ? "(unchanged)" : string.Join(", ", update.Tags))}");
        Console.WriteLine($"  title:       {update.Title ?? "(unchanged)"}");
        Console.WriteLine($"  description: {(update.Description is null ? "(unchanged)" : $"{update.Description.Length} characters")}");
        Console.WriteLine($"  visibility:  {update.Visibility?.ToString() ?? "(unchanged)"}");
        Console.WriteLine($"  change note: {(update.ChangeNote.Length == 0 ? "(none)" : update.ChangeNote)}");

        foreach (var file in files.Order(StringComparer.Ordinal))
        {
            Console.WriteLine($"    {Path.GetRelativePath(contentDirectory!, file).Replace('\\', '/')}");
        }

        if (!string.IsNullOrEmpty(update.Description))
        {
            Console.WriteLine("  description text:");
            foreach (var line in update.Description.Split('\n'))
            {
                Console.WriteLine($"    {line}");
            }
        }

        return new WorkshopResult(NeedsLegalAgreement: false);
    }

    public void Dispose()
    {
    }
}
