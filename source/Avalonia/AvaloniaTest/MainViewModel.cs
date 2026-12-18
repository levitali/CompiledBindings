using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace AvaloniaTest;

public sealed class MainViewModel : INotifyPropertyChanged
{
	private string _name = "Avalonia";
	private int _count;

	public event PropertyChangedEventHandler? PropertyChanged;

	public string Name
	{
		get => _name;
		set
		{
			if (_name == value)
				return;

			_name = value;
			OnPropertyChanged();
			OnPropertyChanged(nameof(Greeting));
			OnPropertyChanged(nameof(Message));
		}
	}

	public int Count
	{
		get => _count;
		private set
		{
			_count = value;
			OnPropertyChanged();
			OnPropertyChanged(nameof(Message));
		}
	}

	public string Greeting => $"Hello, {Name}!";
	public string Message => $"The generated binding observed {Count} click(s).";

	public void Increment() => Count++;

	private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
		PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
