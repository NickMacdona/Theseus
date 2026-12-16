namespace Theseus.Core.Inbox;

/// <summary>A desktop notification: a title line and a body.</summary>
public sealed record OwnerNotice(string Title, string Body);

/// <summary>Shows a notification outside the window. Called on the UI thread.</summary>
public interface IOwnerNotifier
{
    void Show(OwnerNotice notice);
}

/// <summary>The words the owner sees outside the board for what is waiting on him.</summary>
public static class OwnerNoticeText
{
    /// <summary>The longest title a notification area balloon takes.</summary>
    public const int MaxTitleLength = 63;

    public const int MaxBodyLength = 200;

    /// <summary>The longest tooltip a notification area icon takes.</summary>
    public const int MaxTrayTipLength = 127;

    public const string AppName = "Theseus";

    public static OwnerNotice For(WaitingItem item)
    {
        ArgumentNullException.ThrowIfNull(item);

        string title = item.Kind switch
        {
            WaitingKind.Question => $"Question from {item.CardTitle}",
            WaitingKind.Step => $"Step for you from {item.CardTitle}",
            _ => $"Proposal from {item.CardTitle}",
        };
        string body = item.Kind == WaitingKind.Proposal ? $"Proposes a card: {Collapse(item.Text)}" : Collapse(item.Text);

        return new OwnerNotice(Cut(title, MaxTitleLength), Cut(body, MaxBodyLength));
    }

    public static OwnerNotice Summary(int count) =>
        new($"{AppName} inbox", $"{count} items are waiting on you.");

    /// <summary>The toolbar's words for the count; empty at zero, when the button is hidden.</summary>
    public static string Waiting(int count) => count == 0 ? string.Empty : $"{count} waiting on you";

    /// <summary>The number on the taskbar button, or null for none.</summary>
    public static string? Overlay(int count) => count switch
    {
        <= 0 => null,
        > 9 => "9+",
        _ => count.ToString(System.Globalization.CultureInfo.InvariantCulture),
    };

    public static string TrayTip(int count) =>
        Cut(count == 0 ? $"{AppName} - nothing is waiting on you" : $"{AppName} - {Waiting(count)}", MaxTrayTipLength);

    private static string Collapse(string text) =>
        string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static string Cut(string text, int length) =>
        text.Length <= length ? text : text[..(length - 3)].TrimEnd() + "...";
}
