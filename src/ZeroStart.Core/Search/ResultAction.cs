namespace ZeroStart.Core.Search;

public sealed record ResultAction(
    string Title,
    Shortcut? Shortcut,
    Func<ActionContext, Task> Execute,
    bool Destructive = false);
