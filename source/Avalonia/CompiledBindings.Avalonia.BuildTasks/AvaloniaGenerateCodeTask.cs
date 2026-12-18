using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Xml.Linq;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;

namespace CompiledBindings;

public sealed class AvaloniaGenerateCodeTask : Task, ICancelableTask
{
	private CancellationTokenSource? _cancellationTokenSource;

	[Required] public required string LangVersion { get; init; }
	[Required] public required string MSBuildVersion { get; init; }
	[Required] public required ITaskItem[] ReferenceAssemblies { get; init; }
	[Required] public required string LocalAssembly { get; init; }
	[Required] public required string ProjectPath { get; init; }
	[Required] public required string IntermediateOutputPath { get; init; }
	[Required] public required string RootNamespace { get; init; }
	[Required] public required string AssemblyName { get; init; }
	[Required] public required ITaskItem[] XamlFiles { get; init; }

	[Output] public ITaskItem[] GeneratedCodeFiles { get; private set; } = [];
	[Output] public ITaskItem[] GeneratedXamlFiles { get; private set; } = [];

	public ITaskItem[]? Usings { get; init; }
	public string? Nullable { get; init; }
	public bool AttachDebugger { get; init; }

	public override bool Execute()
	{
		try
		{
			if (AttachDebugger)
			{
				System.Diagnostics.Debugger.Launch();
			}

			TypeInfo.EnableNullables = string.Equals(Nullable, "enable", StringComparison.OrdinalIgnoreCase);
			_cancellationTokenSource = new CancellationTokenSource();

			TypeInfoUtils.LoadReferences(ReferenceAssemblies.Select(a => a.ItemSpec));
			TypeInfoUtils.LoadLocalAssembly(LocalAssembly);

			var helperNamespace = GenerateUtils.GenerateCompiledBindingsHelperNs(RootNamespace, AssemblyName, "Avalonia");
			var parser = new AvaloniaXamlDomParser();
			var generator = new AvaloniaCodeGenerator(helperNamespace, LangVersion, MSBuildVersion);
			var codeFiles = new List<ITaskItem>();
			var xamlFiles = new List<ITaskItem>();

			var documents = XamlFiles
				.Distinct(f => f.GetMetadata("FullPath"))
				.Select(item => (item, path: item.GetMetadata("FullPath")))
				.Select(entry => (entry.item, entry.path,
					document: XDocument.Load(entry.path, LoadOptions.PreserveWhitespace | LoadOptions.SetLineInfo)))
				.ToList();

			var documentNamespaces = XamlNamespace.GetGlobalNamespaces(documents.Select(d => d.document));
			var globalUsings = (Usings ?? [])
				.Select(i => (prefix: i.GetMetadata("Prefix"), ns: i.ItemSpec))
				.Where(i => !string.IsNullOrEmpty(i.prefix))
				.Select(i => new XamlNamespace(i.prefix, "global using:" + i.ns));
			parser.KnownNamespaces = documentNamespaces.Union(globalUsings, n => n.Prefix).ToList();

			foreach (var (item, path, document) in documents)
			{
				if (_cancellationTokenSource.IsCancellationRequested)
				{
					return true;
				}

				var outputItem = item;
				var xclass = document.Root?.Attribute(parser.xClass);
				if (xclass != null)
				{
					var relativePath = item.GetMetadata("Link");
					if (string.IsNullOrEmpty(relativePath))
					{
						relativePath = item.ItemSpec;
					}

					var parseResult = parser.Parse(
						path,
						relativePath,
						document,
						(line, startColumn, endColumn, message) =>
							Log.LogError(null, null, null, path, line, startColumn, line, endColumn, message));

					if (parseResult == null)
					{
						return false;
					}

					if (parseResult.GenerateCode)
					{
						var outputDirectory = Path.Combine(IntermediateOutputPath, "compiledbindings");
						var generatedCode = Path.Combine(
							outputDirectory,
							Path.ChangeExtension(relativePath, ".g.m.cs"));
						Directory.CreateDirectory(Path.GetDirectoryName(generatedCode));
						File.WriteAllText(generatedCode, generator.GenerateCode(parseResult));
						codeFiles.Add(new TaskItem(generatedCode));

						ProcessXaml(document, parseResult, parser, helperNamespace);

						var generatedXaml = Path.Combine(outputDirectory, "xaml", relativePath);
						Directory.CreateDirectory(Path.GetDirectoryName(generatedXaml));
						File.WriteAllText(generatedXaml, document.ToString(SaveOptions.DisableFormatting));

						outputItem = new TaskItem(generatedXaml);
						item.CopyMetadataTo(outputItem);
						outputItem.SetMetadata("Link", relativePath);
					}
				}

				xamlFiles.Add(outputItem);
			}

			if (codeFiles.Count > 0)
			{
				var helperFile = Path.Combine(
					IntermediateOutputPath,
					"compiledbindings",
					"CompiledBindingsHelper.Avalonia.cs");
				File.WriteAllText(helperFile, generator.GenerateCompiledBindingsHelper());
				codeFiles.Add(new TaskItem(helperFile));
			}

			GeneratedCodeFiles = codeFiles.ToArray();
			GeneratedXamlFiles = xamlFiles.ToArray();
			return !Log.HasLoggedErrors;
		}
		catch (GeneratorException ex)
		{
			Log.LogError(null, null, null, ex.File, ex.LineNumber, ex.ColumnNumber,
				ex.EndLineNumber, ex.EndColumnNumber, ex.Message);
			return false;
		}
		catch (Exception ex)
		{
			Log.LogErrorFromException(ex, true);
			return false;
		}
		finally
		{
			TypeInfoUtils.Cleanup();
		}
	}

	public void Cancel() => _cancellationTokenSource?.Cancel();

	private static void ProcessXaml(
		XDocument document,
		SimpleXamlDom parseResult,
		AvaloniaXamlDomParser parser,
		string helperNamespace)
	{
		if (parseResult.DataTemplates.Any(template => template.GenerateClass))
		{
			var helperXmlNamespace = $"using:{helperNamespace}";
			var localXmlNamespace = $"using:{parseResult.TargetType!.Reference.Namespace}";
			EnsureNamespace(document, helperXmlNamespace);
			EnsureNamespace(document, localXmlNamespace);

			var helper = (XNamespace)helperXmlNamespace;
			var local = (XNamespace)localXmlNamespace;
			for (var index = 0; index < parseResult.DataTemplates.Count; index++)
			{
				var template = parseResult.DataTemplates[index];
				if (template.GenerateClass)
				{
					var root = template.RootElement.Elements().First();
					root.Add(
						new XElement(
							helper + "CompiledBindingsHelper.Bindings",
							new XElement(
								local + $"{parseResult.TargetType.Reference.Name}_DataTemplate{index}",
								template.EnumerateResources()
									.Select(resource => new XAttribute(
										resource.name,
										$"{{StaticResource {resource.name}}}")))));
				}
			}
		}

		foreach (var obj in parseResult.EnumerateAllObjects().Where(o => !o.NameExplicitlySet && o.Name != null))
		{
			((XElement)obj.XamlNode.Element).Add(new XAttribute(parser.xName, obj.Name));
		}

		foreach (var property in parseResult.EnumerateAllProperties())
		{
			property.XamlNode.Element.Parent?.Attribute(property.XamlNode.Name)?.Remove();
		}

		foreach (var attribute in document.Root!.DescendantsAndSelf().SelectMany(element => element.Attributes()).Where(attribute => attribute.Name.Namespace == SimpleXamlDomParser.mxNamespace).ToList())
		{
			attribute.Remove();
		}
	}

	private static void EnsureNamespace(XDocument document, string xmlNamespace)
	{
		if (document.Root!.Attributes().Any(a => a.Name.Namespace == XNamespace.Xmlns && a.Value == xmlNamespace))
		{
			return;
		}

		var index = 0;
		string prefix;
		do
		{
			prefix = "g" + index++;
		}
		while (document.Root.Attributes().Any(a =>
			a.Name.Namespace == XNamespace.Xmlns && a.Name.LocalName == prefix));

		document.Root.Add(new XAttribute(XNamespace.Xmlns + prefix, xmlNamespace));
	}
}

public sealed class AvaloniaXamlDomParser : SimpleXamlDomParser
{
	private static readonly XNamespace AvaloniaNamespace = "https://github.com/avaloniaui";
	private static readonly XNamespace XamlNamespace = "http://schemas.microsoft.com/winfx/2006/xaml";
	private ILookup<string, string>? _namespaceMappings;

	public AvaloniaXamlDomParser()
		: base(
			AvaloniaNamespace,
			XamlNamespace,
			TypeInfo.GetTypeThrow("Avalonia.Data.Converters.IValueConverter"),
			TypeInfo.GetTypeThrow("Avalonia.Data.BindingBase"),
			TypeInfo.GetTypeThrow("Avalonia.AvaloniaObject"),
			TypeInfo.GetTypeThrow("Avalonia.AvaloniaProperty"))
	{
	}

	protected override IEnumerable<string> GetClrNsFromXmlNs(string xmlNs)
	{
		_namespaceMappings ??= TypeInfoUtils.Assemblies
			.SelectMany(assembly => assembly.CustomAttributes
				.Where(attribute => attribute.AttributeType.FullName == "Avalonia.Metadata.XmlnsDefinitionAttribute"))
			.Select(attribute => (
				XmlNamespace: (string)attribute.ConstructorArguments[0].Value,
				ClrNamespace: (string)attribute.ConstructorArguments[1].Value))
			.ToLookup(mapping => mapping.XmlNamespace, mapping => mapping.ClrNamespace);

		return _namespaceMappings[xmlNs];
	}

	protected override ExtenstionType? IsMemExtension(XName name)
	{
		return base.IsMemExtension(name) ??
			(name.Namespace == XamlNamespace
				? name.LocalName switch
				{
					"Bind" or "BindExtension" => ExtenstionType.Bind,
					"Set" or "SetExtension" => ExtenstionType.Set,
					_ => null
				}
				: null);
	}

	protected override bool CanSetBindingTypeProperty => true;

	public override bool IsDataContextSupported(TypeInfo type) =>
		TypeInfo.GetTypeThrow("Avalonia.StyledElement").IsAssignableFrom(type);
}

public sealed class AvaloniaCodeGenerator : SimpleXamlDomCodeGenerator
{
	private readonly string _helperNamespace;

	public AvaloniaCodeGenerator(string helperNamespace, string langVersion, string msbuildVersion)
		: base(
			new AvaloniaBindingsCodeGenerator(helperNamespace, langVersion, msbuildVersion),
			helperNamespace,
			"Data",
			"System.EventArgs",
			"Avalonia.Controls.Control",
			"global::Avalonia.Controls.ControlExtensions.FindControl<global::{0}>({1}, \"{2}\")",
			false,
			true,
			langVersion,
			msbuildVersion)
	{
		_helperNamespace = helperNamespace;
	}

	protected override void GenerateVariablesInitializations(StringBuilder output, GeneratedClass parseResult, string rootElement, bool isDataTemplate)
	{
		foreach (var obj in parseResult.XamlObjects.Where(obj => obj.Name != null))
		{
			output.AppendLine($@"{obj.Name} = global::Avalonia.Controls.ControlExtensions.FindControl<global::{obj.Type.Reference.GetCSharpFullName()}>({rootElement}, ""{obj.Name}"");");
		}
		output.AppendLine();
	}
	protected override string CreateGetResourceCode(string resourceName, int varIndex) =>
		$@"this.TryFindResource(""{resourceName}"", out var r{varIndex}) ? r{varIndex} : throw new global::System.Exception(""Resource '{resourceName}' not found."")";

	public string GenerateCompiledBindingsHelper() =>
$@"{GenerateFileHeader()}

namespace {_helperNamespace}
{{
	internal static class CompiledBindingsHelper
	{{
{BindingsCodeGenerator.CompiledBindingsHelperBaseCode}
		public static readonly global::Avalonia.AttachedProperty<IGeneratedDataTemplate> BindingsProperty =
			global::Avalonia.AvaloniaProperty.RegisterAttached<CompiledBindingsHelperHost, global::Avalonia.Controls.Control, IGeneratedDataTemplate>(""Bindings"");

		static CompiledBindingsHelper()
		{{
			BindingsProperty.Changed.Subscribe(new BindingsObserver());
		}}

		public static IGeneratedDataTemplate GetBindings(global::Avalonia.AvaloniaObject target) =>
			target.GetValue(BindingsProperty);

		public static void SetBindings(global::Avalonia.AvaloniaObject target, IGeneratedDataTemplate value) =>
			target.SetValue(BindingsProperty, value);

		private sealed class CompiledBindingsHelperHost : global::Avalonia.AvaloniaObject {{ }}

		private sealed class BindingsObserver : global::System.IObserver<global::Avalonia.AvaloniaPropertyChangedEventArgs>
		{{
			public void OnNext(global::Avalonia.AvaloniaPropertyChangedEventArgs change)
			{{
				if (change.Sender is not global::Avalonia.Controls.Control control)
					return;

				(change.OldValue as IGeneratedDataTemplate)?.Cleanup(control);
				(change.NewValue as IGeneratedDataTemplate)?.Initialize(control);
			}}

			public void OnError(global::System.Exception error) {{ }}
			public void OnCompleted() {{ }}
		}}
	}}

	internal interface IGeneratedDataTemplate
	{{
		void Initialize(global::Avalonia.Controls.Control rootElement);
		void Cleanup(global::Avalonia.Controls.Control rootElement);
	}}
}}";
}

public sealed class AvaloniaBindingsCodeGenerator : BindingsCodeGenerator
{
	public AvaloniaBindingsCodeGenerator(string helperNamespace, string langVersion, string msbuildVersion)
		: base(helperNamespace, langVersion, msbuildVersion)
	{
	}

	protected override string DependencyObjectType => "global::Avalonia.AvaloniaObject";

	protected override void GenerateBindingsExtraFieldDeclarations(StringBuilder output, BindingsClass bindingsData)
	{
		foreach (var binding in bindingsData.TwoWayEvents.Where(e => e.Bindings[0].DependencyProperty != null))
		{
			output.AppendLine(
$@"			private global::System.EventHandler<global::Avalonia.AvaloniaPropertyChangedEventArgs> _targetHandler{binding.Index};");
		}
	}

	protected override void GenerateSetDependencyPropertyChangedCallback(StringBuilder output, TwoWayBinding binding, string targetExpr)
	{
		var first = binding.Bindings[0];
		var property = $"global::{first.Property.Object.Type.Reference.GetCSharpFullName()}.{first.Property.MemberName}Property";
		output.AppendLine(
$@"				_targetHandler{binding.Index} = (sender, args) =>
				{{
					if (args.Property == {property})
						OnTargetChanged{binding.Index}(sender, args);
				}};
				{targetExpr}.PropertyChanged += _targetHandler{binding.Index};");
	}

	protected override void GenerateUnsetDependencyPropertyChangedCallback(StringBuilder output, TwoWayBinding binding, string targetExpr)
	{
		output.AppendLine(
$@"					{targetExpr}.PropertyChanged -= _targetHandler{binding.Index};");
	}

	protected override void GenerateDependencyPropertyChangedCallback(StringBuilder output, string methodName, string? indentation = null)
	{
		output.AppendLine(
$@"{indentation}			private void {methodName}(object sender, global::Avalonia.AvaloniaPropertyChangedEventArgs e)");
	}

	protected override void GenerateDependencyPropertyChangeExtraVariables(StringBuilder output, NotifySource notifySource)
	{
		foreach (var property in notifySource.Properties)
		{
			output.AppendLine(
$@"				global::System.EventHandler<global::Avalonia.AvaloniaPropertyChangedEventArgs> _sourceHandler{notifySource.Index}_{property.Member!.Definition.Name};");
		}
	}

	protected override void GenerateRegisterDependencyPropertyChangeEvent(
		StringBuilder output,
		NotifySource notifySource,
		NotifyProperty notifyProperty,
		string cacheVariable,
		string methodName)
	{
		var property = $"global::{notifySource.SourceExpression.Type.Reference.GetCSharpFullName()}.{notifyProperty.Member!.Definition.Name}Property";
		output.AppendLine(
$@"						_sourceHandler{notifySource.Index}_{notifyProperty.Member.Definition.Name} = (sender, args) =>
						{{
							if (args.Property == {property})
								{methodName}(sender, args);
						}};
						((global::Avalonia.AvaloniaObject){cacheVariable}).PropertyChanged += _sourceHandler{notifySource.Index}_{notifyProperty.Member.Definition.Name};");
	}

	protected override void GenerateUnregisterDependencyPropertyChangeEvent(
		StringBuilder output,
		NotifySource notifySource,
		NotifyProperty notifyProperty,
		string cacheVariable,
		string methodName)
	{
		output.AppendLine(
$@"						((global::Avalonia.AvaloniaObject){cacheVariable}).PropertyChanged -= _sourceHandler{notifySource.Index}_{notifyProperty.Member!.Definition.Name};");
	}
}
