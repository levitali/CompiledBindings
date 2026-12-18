using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace CompiledBindings.Avalonia.Tests;

public sealed class TestViewModel : INotifyPropertyChanged
{
	private string? _name;

	public event PropertyChangedEventHandler? PropertyChanged;

	public string? Name
	{
		get => _name;
		set
		{
			if (_name == value)
			{
				return;
			}

			_name = value;
			PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Name)));
		}
	}

	public void Raise([CallerMemberName] string? propertyName = null) =>
		PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
