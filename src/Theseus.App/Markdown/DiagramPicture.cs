using System.Windows.Media.Imaging;
using Theseus.Model.Markdown;

namespace Theseus.App.Markdown;

/// <summary>A diagram as a window shows it: its picture, or why it is shown as code.</summary>
/// <param name="Picture">The picture, frozen; null when it is shown as code.</param>
/// <param name="Drawing">What drawing it gave.</param>
/// <param name="Unavailable">Why no diagram can be drawn on this machine now, or null.</param>
public sealed record DiagramPicture(BitmapSource? Picture, DiagramDrawing Drawing, string? Unavailable);
