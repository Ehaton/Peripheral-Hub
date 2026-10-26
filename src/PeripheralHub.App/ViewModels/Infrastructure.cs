using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Windows.Input;
using PeripheralHub.Core.Via;

namespace PeripheralHub.App.ViewModels;

public abstract class ObservableObject : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        OnPropertyChanged(name);
        return true;
    }

    protected void OnPropertyChanged([CallerMemberName] string? name = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        CommandManager.InvalidateRequerySuggested();
    }
}

/// <summary>An effect or layer the user can rename. A blank name restores the default.</summary>
public sealed class NamedOption : ObservableObject
{
    readonly Action<NamedOption> renamed;

    public NamedOption(int value, string defaultName, string? customName, Action<NamedOption> renamed)
    {
        Value = value;
        DefaultName = defaultName;
        Name = customName ?? defaultName;
        this.renamed = renamed;
    }

    public int Value { get; }
    public string DefaultName { get; }
    public string Number => $"#{Value}";
    public bool IsRenamed => Name != DefaultName;

    public string Name
    {
        get;
        set
        {
            if (!Set(ref field, string.IsNullOrWhiteSpace(value) ? DefaultName : value.Trim())) return;
            OnPropertyChanged(nameof(IsRenamed));
            renamed?.Invoke(this);
        }
    } = "";
}

public sealed class RelayCommand(Action execute, Func<bool>? canExecute = null) : ICommand
{
    public event EventHandler? CanExecuteChanged
    {
        add => CommandManager.RequerySuggested += value;
        remove => CommandManager.RequerySuggested -= value;
    }

    public bool CanExecute(object? parameter) => canExecute?.Invoke() ?? true;
    public void Execute(object? parameter) => execute();
}

public sealed class RelayCommand<T>(Action<T> execute, Func<T, bool>? canExecute = null) : ICommand
{
    public event EventHandler? CanExecuteChanged
    {
        add => CommandManager.RequerySuggested += value;
        remove => CommandManager.RequerySuggested -= value;
    }

    public bool CanExecute(object? parameter) => parameter is T t && (canExecute?.Invoke(t) ?? true);
    public void Execute(object? parameter) { if (parameter is T t) execute(t); }
}

/// <summary>
/// Runs VIA operations one at a time, in order, off the UI thread (HID I/O can block for a second on
/// timeout), and reports results back on the UI thread.
/// </summary>
public sealed class KeyboardWorker
{
    readonly TaskScheduler ui = TaskScheduler.FromCurrentSynchronizationContext();
    Task queue = Task.CompletedTask;

    /// <summary>Current VIA connection, or null when the keyboard isn't wired.</summary>
    public ViaKeyboard? Via { get; set; }

    public event Action<string>? Failed;

    public void Run<T>(Func<ViaKeyboard, T> work, Action<T>? done = null, Action<Exception>? failed = null)
    {
        var via = Via;
        if (via == null) return;
        var operation = queue.ContinueWith(_ => work(via), TaskScheduler.Default);
        queue = operation;
        operation.ContinueWith(task =>
        {
            if (task.IsFaulted)
            {
                var error = task.Exception!.GetBaseException();
                failed?.Invoke(error);
                Failed?.Invoke($"The keyboard didn't respond: {error.Message}");
            }
            else
            {
                done?.Invoke(task.Result);
            }
        }, ui);
    }

    public void Run(Action<ViaKeyboard> work, Action? done = null, Action<Exception>? failed = null) =>
        Run(via => { work(via); return true; }, done == null ? null : _ => done(), failed);
}
