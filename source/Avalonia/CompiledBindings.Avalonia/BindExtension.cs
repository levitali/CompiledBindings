using System;
using Avalonia;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Markup.Xaml;
using Avalonia.Metadata;

[assembly: XmlnsDefinition("http://schemas.microsoft.com/winfx/2006/xaml", "CompiledBindings.Markup")]

namespace CompiledBindings.Markup;


public sealed class BindExtension : MarkupExtension
{
	public BindExtension()
	{
	}

	public BindExtension(string path)
	{
		Path = path;
	}

	public Type? DataType { get; set; }
	[Content]
	public string? Path { get; set; }
	public string? BindBack { get; set; }
	public BindingMode Mode { get; set; }
	public IValueConverter? Converter { get; set; }
	public object? ConverterParameter { get; set; }
	public object? FallbackValue { get; set; }
	public object? TargetNullValue { get; set; }
	public bool IsItemsSource { get; set; }
	public string? UpdateSourceEventNames { get; set; }
	public string? StringFormat { get; set; }

	public override object ProvideValue(IServiceProvider serviceProvider) => AvaloniaProperty.UnsetValue;
}

public enum BindingMode
{
	OneTime = 0x00,
	OneWay = 0x01,
	OneWayToSource = 0x10,
	TwoWay = 0x11,
}
