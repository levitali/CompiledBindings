using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace AvaloniaTest;

public partial class MainWindow : Window
{
	public MainWindow()
	{
		AvaloniaXamlLoader.Load(this);
	}

	public string SampleTitle => "CompiledBindings Avalonia Sample";
}
