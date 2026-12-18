using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;

namespace CompiledBindings.Avalonia.Tests;

[TestFixture]
public sealed class AxamlIntegrationTests
{
	[OneTimeSetUp]
	public void InitializeAvalonia()
	{
		AppBuilder.Configure<TestApplication>()
			.UseHeadless(new AvaloniaHeadlessPlatformOptions())
			.SetupWithoutStarting();
	}

	[Test]
	public void GeneratedBindings_InitializeFromAxaml()
	{
		var viewModel = new TestViewModel { Name = "initial" };
		var view = new MainView { DataContext = viewModel };

		Assert.Multiple(() =>
		{
			Assert.That(view.FindControl<TextBlock>("OneWayText")!.Text, Is.EqualTo("initial"));
			Assert.That(view.FindControl<TextBox>("TwoWayText")!.Text, Is.EqualTo("initial"));
			Assert.That(view.FindControl<TextBlock>("SetText")!.Text, Is.EqualTo("Ready"));
		});
	}

	[Test]
	public void GeneratedOneWayBinding_TracksPropertyChanged()
	{
		var viewModel = new TestViewModel { Name = "before" };
		var view = new MainView { DataContext = viewModel };

		viewModel.Name = "after";

		Assert.That(view.FindControl<TextBlock>("OneWayText")!.Text, Is.EqualTo("after"));
	}

	[Test]
	public void GeneratedTwoWayBinding_WritesBackToViewModel()
	{
		var viewModel = new TestViewModel { Name = "source" };
		var view = new MainView { DataContext = viewModel };

		view.FindControl<TextBox>("TwoWayText")!.Text = "target";

		Assert.That(viewModel.Name, Is.EqualTo("target"));
	}

	private sealed class TestApplication : Application
	{
	}
}
