using System.Windows.Input;

namespace HawkNet.CoreUx.Common.Infrastructure;

public sealed class RelayCommand : ICommand
{
    private readonly Action _execute;
    private readonly Func<bool>? _canExecute;

    /// <summary>Creates a command with the supplied action and optional availability check.</summary>
    public RelayCommand(Action execute, Func<bool>? canExecute = null)
    {
        _execute = execute;
        _canExecute = canExecute;
    }

    public event EventHandler? CanExecuteChanged;

    /// <summary>Returns whether the command can currently run with this parameter.</summary>
    public bool CanExecute(object? parameter)
    {
        return _canExecute?.Invoke() ?? true;
    }

    /// <summary>Invokes the command action when it can run.</summary>
    public void Execute(object? parameter)
    {
        if (CanExecute(parameter))
        {
            _execute();
        }
    }

    /// <summary>Asks command listeners to reevaluate whether execution is available.</summary>
    public void RaiseCanExecuteChanged()
    {
        CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    }
}

public sealed class RelayCommand<T> : ICommand
{
    private readonly Action<T> _execute;
    private readonly Func<T, bool>? _canExecute;

    /// <summary>Creates a command with the supplied action and optional availability check.</summary>
    public RelayCommand(Action<T> execute, Func<T, bool>? canExecute = null)
    {
        _execute = execute;
        _canExecute = canExecute;
    }

    public event EventHandler? CanExecuteChanged;

    /// <summary>Returns whether the command can currently run with this parameter.</summary>
    public bool CanExecute(object? parameter)
    {
        return parameter is T value && (_canExecute?.Invoke(value) ?? true);
    }

    /// <summary>Invokes the command action when it can run.</summary>
    public void Execute(object? parameter)
    {
        if (parameter is T value && CanExecute(value))
        {
            _execute(value);
        }
    }

    /// <summary>Asks command listeners to reevaluate whether execution is available.</summary>
    public void RaiseCanExecuteChanged()
    {
        CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    }
}
