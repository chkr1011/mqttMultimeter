using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using mqttMultimeter.Logging;
using mqttMultimeter.Services.State;
using ReactiveUI;
using ReactiveUI.Primitives;

namespace mqttMultimeter.Pages.Settings;

/// <summary>
/// The log settings being edited. Nothing changes until they are applied.
/// </summary>
public sealed class LogSettingsViewModel : SettingsSectionViewModel
{
    readonly ApplicationLog _applicationLog;
    readonly StateService _stateService;

    public LogSettingsViewModel(ApplicationLog applicationLog, StateService stateService)
    {
        _applicationLog = applicationLog ?? throw new ArgumentNullException(nameof(applicationLog));
        _stateService = stateService ?? throw new ArgumentNullException(nameof(stateService));

        var settings = applicationLog.Settings;
        IsFileEnabled = settings.FileEnabled;
        SelectedLevel = settings.MinimumLevel;

        // The state file can hold another level than the usual ones. It is offered then, not replaced.
        Levels = [.. new[] { LogLevel.Debug, LogLevel.Information, LogLevel.Warning, LogLevel.Error }.Union([settings.MinimumLevel]).Order()];

        ApplyCommand = ReactiveCommand.CreateFromTask(Apply);
        RefreshStatus();
    }

    public override string Title => "Log";

    /// <summary>
    /// Cannot run again while it runs.
    /// </summary>
    public ReactiveCommand<RxVoid, RxVoid> ApplyCommand { get; }

    public string? FileStatus
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool IsFileEnabled
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public IReadOnlyList<LogLevel> Levels { get; }

    public LogLevel SelectedLevel
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    /// <summary>
    /// Shows the state of the applied settings. Writing the file can fail at any time.
    /// </summary>
    public void RefreshStatus()
    {
        if (!_applicationLog.Settings.FileEnabled)
        {
            FileStatus = "The log file is off.";
        }
        else if (_applicationLog.FileFailure is { } failure)
        {
            FileStatus = $"The log file cannot be written: {failure}";
        }
        else if (_applicationLog.HasDroppedFileEntries)
        {
            FileStatus = $"The log is written to {_applicationLog.Folder}, but some entries are missing because the disk was too slow.";
        }
        else
        {
            FileStatus = $"The log is written to {_applicationLog.Folder}";
        }
    }

    async Task Apply()
    {
        var settings = _applicationLog.Settings with { MinimumLevel = SelectedLevel, FileEnabled = IsFileEnabled };

        // Opening the file touches the disk.
        await Task.Run(() => _applicationLog.Apply(settings));
        RefreshStatus();

        try
        {
            await _stateService.Save(LoggingSettings.StateKey, settings);
        }
        catch (Exception exception)
        {
            // The settings stay active, they are only not there at the next start.
            App.ShowException(exception);
        }
    }
}
