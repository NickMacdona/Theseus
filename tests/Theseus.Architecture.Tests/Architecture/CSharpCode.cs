using System.Text;

namespace Theseus.Tests.Architecture;

/// <summary>
/// One C# source file with its comments blanked out, so a scan counts what the code does and not what its doc comments
/// mention: a summary naming <c>Refresh()</c> is not a call to it. String literals are kept, since text such as a URL's
/// <c>//</c> must not be mistaken for a comment. Line breaks are kept, so line counts still match the file.
/// </summary>
public sealed class CSharpCode
{
    /// <summary>Reads a file and blanks its comments.</summary>
    public CSharpCode(string path, string relativePath)
    {
        Path = path;
        RelativePath = relativePath.Replace('\\', '/');
        Text = File.ReadAllText(path);
        Code = WithoutComments(Text);
    }

    /// <summary>The file's full path.</summary>
    public string Path { get; }

    /// <summary>The path from the repository root, with forward slashes, as baselines name files.</summary>
    public string RelativePath { get; }

    /// <summary>The file as written.</summary>
    public string Text { get; }

    /// <summary>The file with every comment replaced by spaces.</summary>
    public string Code { get; }

    private static string WithoutComments(string text)
    {
        StringBuilder result = new(text.Length);
        int index = 0;

        while (index < text.Length)
        {
            char current = text[index];
            char next = index + 1 < text.Length ? text[index + 1] : '\0';

            if (current == '/' && next == '/')
            {
                while (index < text.Length && text[index] != '\n')
                {
                    result.Append(text[index] == '\r' ? '\r' : ' ');
                    index++;
                }
            }
            else if (current == '/' && next == '*')
            {
                int end = text.IndexOf("*/", index + 2, StringComparison.Ordinal);
                int stop = end < 0 ? text.Length : end + 2;

                for (; index < stop; index++)
                {
                    result.Append(text[index] is '\n' or '\r' ? text[index] : ' ');
                }
            }
            else if (current == '"' && next == '"' && index + 2 < text.Length && text[index + 2] == '"')
            {
                int end = text.IndexOf("\"\"\"", index + 3, StringComparison.Ordinal);
                int stop = end < 0 ? text.Length : end + 3;

                result.Append(text, index, stop - index);
                index = stop;
            }
            else if (current == '"')
            {
                bool verbatim = index > 0 && (text[index - 1] == '@' || (text[index - 1] == '$' && index > 1 && text[index - 2] == '@'));
                int stop = StringEnd(text, index + 1, verbatim);

                result.Append(text, index, stop - index);
                index = stop;
            }
            else if (current == '\'')
            {
                int stop = index + 1;

                while (stop < text.Length && text[stop] != '\'' && text[stop] != '\n')
                {
                    stop += text[stop] == '\\' ? 2 : 1;
                }

                stop = Math.Min(stop + 1, text.Length);
                result.Append(text, index, stop - index);
                index = stop;
            }
            else
            {
                result.Append(current);
                index++;
            }
        }

        return result.ToString();
    }

    private static int StringEnd(string text, int index, bool verbatim)
    {
        while (index < text.Length)
        {
            if (verbatim && text[index] == '"' && index + 1 < text.Length && text[index + 1] == '"')
            {
                index += 2;
            }
            else if (!verbatim && text[index] == '\\')
            {
                index += 2;
            }
            else if (text[index] == '"' || (!verbatim && text[index] == '\n'))
            {
                return index + 1;
            }
            else
            {
                index++;
            }
        }

        return text.Length;
    }
}
