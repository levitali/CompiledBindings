using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace CompiledBindings.Avalonia.Tests;

public partial class MainView : UserControl
{
	public MainView()
	{
		AvaloniaXamlLoader.Load(this);
	}

	public string Greeting => "Ready";
}
