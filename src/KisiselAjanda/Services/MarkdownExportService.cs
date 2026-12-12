using System.Text;
using KisiselAjanda.Models;

namespace KisiselAjanda.Services;

public static class MarkdownExportService
{
    public static string ExportNoteToMarkdown(NoteItem note, string? categoryPath = null)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"# {note.Title}");
        sb.AppendLine();

        var meta = new List<string>();
        if (!string.IsNullOrWhiteSpace(categoryPath)) meta.Add($"**Kategori:** {categoryPath}");
        if (note.Status != ItemStatus.None) meta.Add($"**Durum:** {note.Status.ToDisplayName()}");
        if (note.IsTask) meta.Add($"**Görev:** {(note.IsTaskCompleted ? "Tamamlandı" : "Açık")}");
        if (note.DueDate.HasValue) meta.Add($"**Hedef Tarih:** {note.DueDate.Value:dd.MM.yyyy}");
        meta.Add($"**Güncelleme:** {note.UpdatedAt:dd.MM.yyyy HH:mm}");

        sb.AppendLine(string.Join(" | ", meta));
        sb.AppendLine();
        sb.AppendLine("---");
        sb.AppendLine();

        foreach (var block in note.Blocks.OrderBy(b => b.SortOrder))
        {
            switch (block.Type)
            {
                case BlockType.Text:
                    if (!string.IsNullOrWhiteSpace(block.Content))
                    {
                        sb.AppendLine(block.Content.TrimEnd());
                        sb.AppendLine();
                    }
                    break;

                case BlockType.Checklist:
                    foreach (var item in block.ChecklistItems)
                    {
                        var mark = item.IsChecked ? "x" : " ";
                        sb.AppendLine($"- [{mark}] {item.Text}");
                    }
                    sb.AppendLine();
                    break;

                case BlockType.Code:
                    var lang = string.IsNullOrWhiteSpace(block.Language) ? "" : block.Language.ToLowerInvariant();
                    sb.AppendLine($"```{lang}");
                    sb.AppendLine(block.Content.TrimEnd());
                    sb.AppendLine("```");
                    sb.AppendLine();
                    break;

                case BlockType.Image:
                    var alt = string.IsNullOrWhiteSpace(block.ImageCaption) ? "Görsel" : block.ImageCaption;
                    sb.AppendLine($"![{alt}]({block.ImageRelativePath})");
                    sb.AppendLine();
                    break;

                case BlockType.Pdf:
                    var pdfLabel = string.IsNullOrWhiteSpace(block.Content) ? "PDF Belgesi" : block.Content;
                    sb.AppendLine($"[📄 {pdfLabel}]({block.ImageRelativePath})");
                    if (!string.IsNullOrWhiteSpace(block.ImageCaption))
                        sb.AppendLine($"> {block.ImageCaption}");
                    sb.AppendLine();
                    break;
            }
        }

        return sb.ToString().TrimEnd() + Environment.NewLine;
    }
}
