using Theseus.Model.Settings;

namespace Theseus.Model.Kanban;

/// <summary>
/// The kanban's column widths, collapsed columns and folded rows: one set for the kanban, remembered between runs
/// (projects-kanban spec AC 6, 11, 12, 14). Widths live in <see cref="TheseusSettings.PaneSizes"/>; collapsed columns
/// and folded rows live in <see cref="TheseusSettings.ViewFolds"/>, under keys of their own.
/// </summary>
/// <param name="Widths">Each resized column's width.</param>
/// <param name="Collapsed">The collapsed columns.</param>
/// <param name="FoldedRows">The folded rows, by project name.</param>
public sealed record KanbanLayout(
    IReadOnlyDictionary<KanbanColumn, double> Widths,
    IReadOnlySet<KanbanColumn> Collapsed,
    IReadOnlySet<string> FoldedRows)
{
    /// <summary>The narrowest a column is resized or fitted to.</summary>
    public const double MinWidth = 220;

    /// <summary>The widest.</summary>
    public const double MaxWidth = 560;

    /// <summary>An open column's width before it is resized.</summary>
    public const double DefaultWidth = 240;

    /// <summary>A collapsed column's strip.</summary>
    public const double CollapsedWidth = 72;

    internal const string ColumnsKey = "kanban:columns";

    internal const string RowsKey = "kanban:rows";

    private const string WidthPrefix = "Kanban:";

    /// <summary>Done starts collapsed; every other column starts open at the default width (AC 11).</summary>
    public static KanbanLayout Default { get; } = new(new Dictionary<KanbanColumn, double>(),
        new HashSet<KanbanColumn> { KanbanColumn.Done }, new HashSet<string>(StringComparer.OrdinalIgnoreCase));

    /// <summary>A column's width while open, within the bounds.</summary>
    public double WidthOf(KanbanColumn column) => Widths.TryGetValue(column, out double width) ? Clamp(width) : DefaultWidth;

    /// <summary>A width within <see cref="MinWidth"/> and <see cref="MaxWidth"/>.</summary>
    public static double Clamp(double width) => double.IsFinite(width) ? Math.Clamp(width, MinWidth, MaxWidth) : DefaultWidth;

    /// <summary>With one column's width set, clamped.</summary>
    public KanbanLayout WithWidth(KanbanColumn column, double width) =>
        this with { Widths = new Dictionary<KanbanColumn, double>(Widths) { [column] = Clamp(width) } };

    /// <summary>With one column collapsed or opened.</summary>
    public KanbanLayout WithCollapsed(KanbanColumn column, bool collapsed)
    {
        HashSet<KanbanColumn> set = new HashSet<KanbanColumn>(Collapsed);

        if (collapsed)
        {
            set.Add(column);
        }
        else
        {
            set.Remove(column);
        }

        return this with { Collapsed = set };
    }

    /// <summary>With every column back to its default: open at the default width, Done collapsed; folded rows kept.</summary>
    public KanbanLayout WithColumnsReset() => this with { Widths = new Dictionary<KanbanColumn, double>(), Collapsed = Default.Collapsed };

    /// <summary>With one project's row folded or unfolded.</summary>
    public KanbanLayout WithFolded(string project, bool folded)
    {
        HashSet<string> set = new HashSet<string>(FoldedRows, StringComparer.OrdinalIgnoreCase);

        if (folded)
        {
            set.Add(project);
        }
        else
        {
            set.Remove(project);
        }

        return this with { FoldedRows = set };
    }

    /// <summary>The layout as last left, with <see cref="Default"/> for whatever was never set.</summary>
    public static KanbanLayout From(TheseusSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        Dictionary<KanbanColumn, double> widths = new Dictionary<KanbanColumn, double>();

        foreach (KanbanColumn column in KanbanColumns.All)
        {
            if (settings.PaneSizes.TryGetValue(WidthPrefix + column, out double width))
            {
                widths[column] = Clamp(width);
            }
        }

        HashSet<KanbanColumn> collapsed = settings.ViewFolds.TryGetValue(ColumnsKey, out IReadOnlyList<string>? columns)
            ? columns.Select(name => Enum.TryParse<KanbanColumn>(name, out KanbanColumn column) ? (KanbanColumn?)column : null)
                .OfType<KanbanColumn>().ToHashSet()
            : new HashSet<KanbanColumn>(Default.Collapsed);
        HashSet<string> rows = settings.ViewFolds.TryGetValue(RowsKey, out IReadOnlyList<string>? folded)
            ? new HashSet<string>(folded, StringComparer.OrdinalIgnoreCase)
            : new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        return new KanbanLayout(widths, collapsed, rows);
    }

    /// <summary>The settings with this layout written into them, and nothing else changed.</summary>
    public TheseusSettings Into(TheseusSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        Dictionary<string, double> sizes = settings.PaneSizes.Where(pair => !pair.Key.StartsWith(WidthPrefix, StringComparison.Ordinal))
            .ToDictionary(pair => pair.Key, pair => pair.Value);

        foreach ((KanbanColumn column, double width) in Widths)
        {
            sizes[WidthPrefix + column] = width;
        }

        Dictionary<string, IReadOnlyList<string>> folds = new Dictionary<string, IReadOnlyList<string>>(settings.ViewFolds)
        {
            [ColumnsKey] = [.. Collapsed.Order().Select(column => column.ToString())],
            [RowsKey] = [.. FoldedRows.Order(StringComparer.OrdinalIgnoreCase)],
        };

        return settings with { PaneSizes = sizes, ViewFolds = folds };
    }
}
