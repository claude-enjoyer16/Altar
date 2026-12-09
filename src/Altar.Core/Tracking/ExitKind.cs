namespace Altar.Core.Tracking;

public enum ExitKind { Closed, Crashed }

public static class ExitKinds
{
    public static ExitKind Classify(bool closedByAltar, int? exitCode) =>
        closedByAltar || exitCode == 0 ? ExitKind.Closed : ExitKind.Crashed;

    public static string Describe(ExitKind kind, int? exitCode) => kind == ExitKind.Closed
        ? "Closed"
        : exitCode is { } c ? $"Crashed (code {c})" : "Crashed (exit code unknown)";
}
