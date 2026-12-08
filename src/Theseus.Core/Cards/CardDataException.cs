namespace Theseus.Core.Cards;

/// <summary>A card's file exists but cannot be used. The message names the file.</summary>
public sealed class CardDataException : Exception
{
    public CardDataException(string path, string message)
        : base(message) => Path = path;

    public CardDataException(string path, string message, Exception innerException)
        : base(message, innerException) => Path = path;

    public string Path { get; }
}
