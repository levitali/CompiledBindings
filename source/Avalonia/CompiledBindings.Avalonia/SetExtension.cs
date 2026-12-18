using System;
using Avalonia;
using Avalonia.Markup.Xaml;
using Avalonia.Metadata;

namespace CompiledBindings.Markup;


public sealed class SetExtension : MarkupExtension
{
	public SetExtension()
	{
	}

	public SetExtension(string expression)
	{
		Expression = expression;
	}

	[Content]
	public string? Expression { get; set; }

	public override object ProvideValue(IServiceProvider serviceProvider) => AvaloniaProperty.UnsetValue;
}
