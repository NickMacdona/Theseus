namespace Theseus.Core.Liveness;

public enum PowerTransition
{
    Suspend,
    Resume,
}

/// <summary>The operating system saying the machine is about to sleep or has woken.</summary>
public interface IPowerNotifications
{
    /// <summary>Raised on whatever thread the operating system delivers on.</summary>
    event EventHandler<PowerTransition>? Changed;
}
