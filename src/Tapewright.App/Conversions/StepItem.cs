using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Tapewright.Core.Conversion;

namespace Tapewright.App.Conversions;

/// <summary>One step of making files, on the Recordings screen.</summary>
public sealed partial class StepItem(string name) : ObservableObject
{
    public string Name { get; } = name;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsWorking), nameof(IsDone), nameof(IsFailed), nameof(IsWaiting))]
    public partial StepState State { get; set; }

    [ObservableProperty]
    public partial double Percent { get; set; }

    /// <summary>Gets or sets the short text beside the bar.</summary>
    [ObservableProperty]
    public partial string Summary { get; set; } = string.Empty;

    /// <summary>Gets or sets the numbers behind it.</summary>
    [ObservableProperty]
    public partial string Details { get; set; } = string.Empty;

    public bool IsWaiting => State == StepState.Waiting;

    public bool IsWorking => State == StepState.Working;

    public bool IsDone => State == StepState.Done;

    public bool IsFailed => State == StepState.Failed;

    internal void Show(StepStatus step, TimeSpan length, bool isRecording)
    {
        CultureInfo c = CultureInfo.CurrentCulture;
        State = step.State;
        Percent = step.State == StepState.Done ? 100 : length > TimeSpan.Zero ? Math.Clamp(step.Done / length * 100, 0, 100) : 0;
        TimeSpan behind = length - step.Done;
        Summary = step.State switch
        {
            StepState.Waiting => "Waiting",
            StepState.Done => step.Result ?? "Done",
            StepState.Failed => step.Result is { } reason ? $"Failed. {reason}" : "Failed",
            _ when isRecording => behind < TimeSpan.FromSeconds(20) ? "Keeping up with the tape" : $"{JobItem.Length(behind)} behind the tape",
            _ => Percent.ToString("0", c) + "%",
        };
        Details = step.State == StepState.Waiting
            ? string.Empty
            : $"{step.Done:h\\:mm\\:ss} of tape in {step.Elapsed:h\\:mm\\:ss}, {step.Speed.ToString("0.0", c)}× playing speed";
    }
}
