using GuidanceAssistant.Evals;
using GuidanceAssistant.Evals.Recording;

const int Passed = 0;
const int Failed = 1;
const int NotEvaluated = 2;

RecordingMode? mode = args switch
{
    ["replay"] => RecordingMode.Replay,
    ["record"] => RecordingMode.Record,
    ["record", "--all"] => RecordingMode.RecordAll,
    _ => null,
};
if (mode is null)
{
    await Console.Error.WriteLineAsync("Usage, from the root of the repository: replay | record [--all]");
    return NotEvaluated;
}

Console.OutputEncoding = System.Text.Encoding.UTF8;
using CancellationTokenSource stop = new();
Console.CancelKeyPress += (_, pressed) =>
{
    pressed.Cancel = true;
    stop.Cancel();
};

try
{
    Evaluation evaluation = new(".");
    Report report = await evaluation.RunAsync(mode.Value, stop.Token);
    ReportWriter.Write(report, Path.Combine("evals", "reports"));
    Console.WriteLine(ReportWriter.Text(report));

    if (evaluation.Unreviewed() is { Count: > 0 } unreviewed)
    {
        await Console.Error.WriteLineAsync($"Nobody has checked {string.Join(", ", unreviewed)}.");
        return NotEvaluated;
    }

    return report.Failures.Count == 0 ? Passed : Failed;
}
catch (OperationCanceledException) when (stop.IsCancellationRequested)
{
    await Console.Error.WriteLineAsync("Stopped. What was recorded is kept, and the same command goes on from there.");
    return NotEvaluated;
}
catch (Exception e)
{
    // Every failure here is for the person who ran the command, and the message is written for them.
    await Console.Error.WriteLineAsync($"Not evaluated: {e.Message}");
    return NotEvaluated;
}
