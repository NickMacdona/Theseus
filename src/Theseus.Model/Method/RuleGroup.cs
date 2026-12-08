namespace Theseus.Model.Method;

/// <summary>A group of the method's rules, as one heading or one file holds them.</summary>
/// <param name="Title">Its title.</param>
/// <param name="Introduction">What its file says before its first rule, as Markdown; empty when nothing.</param>
/// <param name="Rules">Its rules, in file order.</param>
/// <param name="Source">Where it is written.</param>
public sealed record RuleGroup(string Title, string Introduction, IReadOnlyList<MethodRule> Rules, MethodSource Source);
