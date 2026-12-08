# Coding rules

The rules every change keeps, in every repo that runs the method. Each says why in one line and shows the shape.
Every review checks the changed files against them. A repo's `AGENTS.md` names its build and its own decisions; it
may add rules, and never contradicts these. Where a repo's build can refuse a breach, it does: a rule only written down
is a rule sessions keep breaking.

Examples are in C#, where most of these rules first came from; the rules hold in any language that has the construct.

## Naming and structure carry the meaning

Why: a name is read every time the code is; a comment is read once, believed, and left behind when the code changes.

Prefer a better name, a small extracted method or class, or a type that makes a mistake impossible, over a comment.

```csharp
// Wrong
if (user.Age >= 18 && user.Country == "GB") // can buy
// Right
if (user.MayBuyAlcohol())
```

## Small classes, and never a partial split

Why: a class split across partial files is still one large class with shared state, and a reader must read every file.

A class or method too long to read is split into smaller, well-named classes, with a thin class passing each call on
if callers need one place. Never split a class into `partial` files to shorten it. Generated partials (a XAML
code-behind, a source generator's half) are not a split.

```csharp
// Wrong: ShellViewModel.cs, ShellViewModel.Projects.cs, ShellViewModel.Locks.cs
// Right: ShellViewModel holds a ProjectsPanel and a LocksPanel, each its own small class
```

## Dependencies run one way, and never in a circle

Why: when two namespaces use each other, neither can be understood, tested or changed alone, and the cycle only grows.

- No cycle between namespaces (or packages, or modules): if A uses B, nothing in B uses A, directly or through others.
- Layers depend inward only: the domain knows nothing of storage, the user interface or the outside world; those
  depend on it, through interfaces the domain defines.
- The repo's build checks both, with architecture tests that fail on a cycle or an upward reference. A new exception
  is a decision in the repo's `AGENTS.md`, never a quiet entry in an allow-list.

```csharp
// Wrong: Orders uses Billing.Invoice, and Billing uses Orders.Order
// Right: Billing defines what it needs (IBillable); Orders implements it, and Billing never names Orders
```

## Code reads at a glance

Why: code is read far more often than it is written, and a reader who must hold a long method in their head misreads it.

- A method does one thing and fits on a screen; nesting goes no deeper than two or three levels, using early returns
  rather than an arrow of `if`s.
- No magic numbers or strings: a named constant or a type says what the value means.
- No dead code, unused parameters or commented-out code: source control keeps what was removed.

```csharp
// Wrong
if (order != null) { if (order.Lines.Count > 0) { if (order.Total > 250) { ... } } }
// Right
if (order is null || order.Lines.Count == 0) { return; }
if (order.Total > FreeDeliveryThreshold) { ... }
```

## Behaviour lives with its state

Why: a type switch, or a service that takes the object as its first argument, drops each case's behaviour from the
type that owns it, and a new type silently misses it.

Per-type behaviour is a virtual method with overrides, not a switch on the type, an `is` check or an extension method.
A `SomethingRenderer` or `SomethingHandler` with an interface exists only when something is substituted through it;
otherwise the method goes on the object whose state it uses.

```csharp
// Wrong
string body = renderer.Render(interaction);
// Right
string body = interaction.RenderBody();
```

## One type per file

Why: a reader finds a type by its file name, and a diff of one file is a change to one type.

Each class, record, interface or enum has its own file, named after it, small records included. Private nested types
stay with their parent.

```
Wrong: Results.cs holding SpendSummary and SpendSummaryRow
Right: SpendSummary.cs and SpendSummaryRow.cs
```

## Explicit types

Why: the type is part of what a line says, and a reader without an IDE cannot hover to find it.

Declare locals with their type, in code and tests alike; never `var`.

```csharp
// Wrong
var rows = reader.Read();
// Right
IReadOnlyList<SpendSummaryRow> rows = reader.Read();
```

## Braces on every control structure

Why: a second line added under an unbraced `if` runs every time, and reads as if it does not.

```csharp
// Wrong
if (row is null) return;
// Right
if (row is null)
{
    return;
}
```

## No regions

Why: a region hides length instead of fixing it; a file that needs regions to be navigable needs splitting.

Remove `#region` from any file you touch, splitting the file into well-named types where it was hiding size.

```csharp
// Wrong
#region Path helpers
private static string HomeFolder(string project) => ...
#endregion
// Right: the helpers are their own small class, ProjectPaths
```

## A Program class for every executable

Why: an explicit entry point can be found, named and tested like any other class; top-level statements cannot.

```csharp
// Wrong: Program.cs holding statements with an implicit Main
// Right
public static class Program
{
    public static int Main(string[] args) => new Launcher(args).Run();
}
```

## Comments say only what the code cannot

Why: a reader takes a comment at face value, so a comment that has drifted from the code is a second, wrong source of
truth.

- A comment states intent the code cannot show, in a line or two at the code it guards: a load-bearing oddity, a
  constraint from another system, a failure mode found the hard way, a deliberate scope edge, a surface that must not
  be bypassed.
- It never restates a name, a parameter or the control flow, and never narrates.
- Never history, decisions, state or plans: no names, dates, ticket keys, pull request numbers, TODOs, "was", "now",
  "for now", "later", "not yet". History is in source control; a decision is in the project's decision log or an ADR,
  referred to by its title.
- Doc comments (`///`, JSDoc) only for documentation a consumer reads, such as an API's published contract; not on
  internal types and members.
- Code you change carries its comment with it: fix or delete the comment beside it. A comment you cannot verify is
  worse than none.

```csharp
// Wrong
// Loop over the rows and add each total (changed by J. Smith, 2026-03-01, see TICKET-12)
// Right
// The ledger API returns pence for GBP but whole units for every other currency.
```
