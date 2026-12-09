using Theseus.Core.Pack;

namespace Theseus.Core.Launching;

/// <summary>
/// The command line Claude Code runs for a pack guard. Claude Code hands a hook's command to a shell,
/// which may be <c>cmd.exe</c> or a POSIX shell, so the line is written to mean the same in both: a
/// full path is written with forward slashes, which Windows accepts and neither shell rewrites; a
/// value with a space, a backslash or another character a shell reads is wrapped in double quotes; a
/// character either shell would expand or end a quote on is refused rather than escaped.
/// </summary>
public static class GuardCommandLine
{
    private static readonly char[] Refused = ['"', '%', '$', '`', '\r', '\n', '\0'];

    private static readonly char[] NeedsQuoting =
        [' ', '\t', '\\', '&', '|', '<', '>', '^', '(', ')', ';', '\'', '!', '*', '?', '[', ']', '{', '}', '~', '#', ','];

    /// <exception cref="InvalidOperationException">The command or an argument cannot be passed through both shells unchanged.</exception>
    public static string For(PackGuard guard)
    {
        ArgumentNullException.ThrowIfNull(guard);

        return string.Join(' ', new[] { guard.Command }.Concat(guard.Arguments).Select(value => Word(guard.Name, value)));
    }

    private static string Word(string guard, string value)
    {
        if (value.Length == 0)
        {
            return "\"\"";
        }

        if (value.IndexOfAny(Refused) is int at && at >= 0)
        {
            throw new InvalidOperationException(
                $"The pack guard '{guard}' has the value '{value}', whose character '{Printable(value[at])}' a hook's shell would read "
                + "as more than text. Rename the file or change the argument.");
        }

        string written = Path.IsPathFullyQualified(value) ? value.Replace('\\', '/') : value;

        if (written.EndsWith('\\'))
        {
            throw new InvalidOperationException(
                $"The pack guard '{guard}' has the value '{value}', whose closing backslash would escape the quote around it.");
        }

        return written.IndexOfAny(NeedsQuoting) >= 0 ? $"\"{written}\"" : written;
    }

    private static string Printable(char character) => character switch
    {
        '\r' => "\\r",
        '\n' => "\\n",
        '\0' => "\\0",
        _ => character.ToString(),
    };
}
