using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;

namespace DiRT1VR.Wpf;

// Just enough MVVM for the launcher (no packages): change notification and commands.
internal abstract class ObservableObject : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected void Raise([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    protected void Raise(params string[] names)
    {
        foreach (var name in names) PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        Raise(name);
        return true;
    }

    // A property kept in another object (the launcher's settings): apply it when it changes.
    protected bool Set<T>(T current, T value, Action<T> apply, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(current, value)) return false;
        apply(value);
        Raise(name);
        return true;
    }
}

internal sealed class RelayCommand(Action<object?> run, Func<object?, bool>? can = null) : ICommand
{
    public RelayCommand(Action run, Func<bool>? can = null) : this(_ => run(), can is null ? null : _ => can()) { }

    public event EventHandler? CanExecuteChanged
    {
        add => CommandManager.RequerySuggested += value;
        remove => CommandManager.RequerySuggested -= value;
    }

    public bool CanExecute(object? parameter) => can?.Invoke(parameter) ?? true;
    public void Execute(object? parameter) => run(parameter);
}

// An async command that cannot run twice at once.
internal sealed class AsyncCommand(Func<Task> run, Func<bool>? can = null) : ICommand
{
    private bool running;

    public event EventHandler? CanExecuteChanged
    {
        add => CommandManager.RequerySuggested += value;
        remove => CommandManager.RequerySuggested -= value;
    }

    public bool CanExecute(object? parameter) => !running && (can?.Invoke() ?? true);

    public async void Execute(object? parameter)
    {
        if (running) return;
        running = true;
        CommandManager.InvalidateRequerySuggested();
        try { await run(); }
        finally
        {
            running = false;
            CommandManager.InvalidateRequerySuggested();
        }
    }
}
