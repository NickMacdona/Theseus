namespace Theseus.Model.Method;

/// <summary>A method file is not in the shape it is read in.</summary>
public sealed class MethodFormatException : Exception
{
    /// <summary>Creates the exception.</summary>
    public MethodFormatException()
    {
    }

    /// <summary>Creates the exception with its reason.</summary>
    public MethodFormatException(string message)
        : base(message)
    {
    }

    /// <summary>Creates the exception with its reason and cause.</summary>
    public MethodFormatException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>Creates the exception for a line.</summary>
    /// <param name="line">The line, from 1.</param>
    /// <param name="reason">Why, in plain words.</param>
    public MethodFormatException(int line, string reason)
        : base(reason)
    {
        Line = line;
    }

    /// <summary>The line it could not read, from 1.</summary>
    public int Line { get; } = 1;
}
