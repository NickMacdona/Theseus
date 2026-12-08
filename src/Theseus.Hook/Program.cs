using System.Text;
using Theseus.Core.Mailbox;
using Theseus.Core.Stopping;

// Everything this does is decided in HookProgram, which is tested. What is left here is the part
// that needs a process: reading standard input, and writing the answer.
StopHookDelivery delivery = HookProgram.Run(args, ReadStandardInput, Environment.GetEnvironmentVariable, DateTimeOffset.UtcNow);

Console.Out.Write(delivery.StandardOutput);
Console.Error.Write(delivery.StandardError);

return delivery.ExitCode;

// The bytes are decoded as UTF-8 rather than taken from Console.In, whose decoding follows the
// console's code page: a byte-order mark arrives as three mojibake characters that way, which no
// trimming for the one character it should have been will remove.
static string ReadStandardInput()
{
    using Stream standardInput = Console.OpenStandardInput();
    using MemoryStream received = new();

    standardInput.CopyTo(received);

    ReadOnlySpan<byte> bytes = new(received.GetBuffer(), 0, (int)received.Length);
    ReadOnlySpan<byte> preamble = Encoding.UTF8.Preamble;

    return Encoding.UTF8.GetString(bytes.StartsWith(preamble) ? bytes[preamble.Length..] : bytes);
}
