namespace Theseus.Model.Persistence;

/// <summary>A store whose changes may wait, and which writes what is waiting when Theseus closes.</summary>
public interface IDeferredWrite
{
    /// <summary>Writes any change still waiting, before returning.</summary>
    void Flush();
}
