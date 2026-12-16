using System.Windows;
using Theseus.Core.Inbox;
using Forms = System.Windows.Forms;

namespace Theseus.App.Features.Inbox;

/// <summary>
/// The application's icon in the notification area. Windows 10 and 11 show its balloon as a toast,
/// which a plain file-copy install can raise without registering an application identity.
/// </summary>
internal sealed class TrayNotifier : ITrayNotifier
{
    private static readonly Uri IconUri = new("pack://application:,,,/Assets/theseus.ico");

    private readonly Forms.NotifyIcon _icon;
    private readonly System.Drawing.Icon _image;

    public TrayNotifier(Action opened)
    {
        ArgumentNullException.ThrowIfNull(opened);

        using (System.IO.Stream stream = Application.GetResourceStream(IconUri)?.Stream
                               ?? throw new InvalidOperationException($"The application icon {IconUri} is not in the assembly."))
        {
            _image = new System.Drawing.Icon(stream, Forms.SystemInformation.SmallIconSize);
        }

        _icon = new Forms.NotifyIcon { Icon = _image, Text = OwnerNoticeText.TrayTip(0) };
        _icon.BalloonTipClicked += (_, _) => opened();
        _icon.MouseClick += (_, click) =>
        {
            if (click.Button == Forms.MouseButtons.Left)
            {
                opened();
            }
        };
        _icon.Visible = true;
    }

    public void Show(OwnerNotice notice)
    {
        ArgumentNullException.ThrowIfNull(notice);

        _icon.ShowBalloonTip(0, notice.Title, notice.Body, Forms.ToolTipIcon.None);
    }

    public void ShowWaitingCount(int count) => _icon.Text = OwnerNoticeText.TrayTip(count);

    public void Dispose()
    {
        // Hidden before it is disposed, so Windows drops the icon at once rather than when the mouse next passes over it.
        _icon.Visible = false;
        _icon.Dispose();
        _image.Dispose();
    }
}
