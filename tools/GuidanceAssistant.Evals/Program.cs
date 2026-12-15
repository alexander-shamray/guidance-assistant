using GuidanceAssistant.Evals;
using GuidanceAssistant.Evals.Recording;

(RecordingMode Mode, bool Forget)? command = args switch
{
    ["replay"] => (RecordingMode.Replay, false),
    ["record"] => (RecordingMode.Record, false),
    ["record", "--all"] => (RecordingMode.Record, true),
    _ => null,
};
if (command is not { } run)
{
    await Console.Error.WriteLineAsync("Usage, from the root of the repository: replay | record [--all]");
    return Report.NotEvaluated;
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
    Report report = await new Evaluation(".").RunAsync(run.Mode, run.Forget, stop.Token);
    ReportWriter.Write(report, Path.Combine("evals", "reports"));
    Console.WriteLine(ReportWriter.Text(report));
    if (report.Unreviewed.Count > 0)
        await Console.Error.WriteLineAsync($"Nobody has checked {string.Join(", ", report.Unreviewed)}.");

    return report.ExitCode;
}
catch (OperationCanceledException) when (stop.IsCancellationRequested)
{
    // After `--all`, a plain `record` would take the old replies for the questions that were not reached.
    await Console.Error.WriteLineAsync(run.Forget
        ? "Stopped. Old and new recordings are mixed now, so run the same command again from the beginning."
        : "Stopped. What was recorded is kept, and the same command goes on from there.");
    return Report.NotEvaluated;
}
catch (Exception e)
{
    // Every failure here is for the person who ran the command, and the message is written for them.
    await Console.Error.WriteLineAsync($"Not evaluated: {e.Message}");
    return Report.NotEvaluated;
}
