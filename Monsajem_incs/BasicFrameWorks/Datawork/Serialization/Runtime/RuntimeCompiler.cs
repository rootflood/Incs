using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Monsajem_Incs.Serialization.Runtime
{
    /// <summary>
    /// Compiles generated C# source into an in-memory assembly.
    /// The generated assembly is loaded into the default AssemblyLoadContext.
    /// </summary>
    public static class RuntimeCompiler
    {
        private static readonly Lazy<MetadataReference[]> References =
            new Lazy<MetadataReference[]>(BuildReferences);

        public static Assembly CompileSource(string code)
        {
            if (string.IsNullOrWhiteSpace(code))
                throw new ArgumentException("Source code cannot be empty.", nameof(code));

            var syntaxTree = CSharpSyntaxTree.ParseText(
                code,
                new CSharpParseOptions(LanguageVersion.Latest));

            var compilation = CSharpCompilation.Create(
                assemblyName: "Monsajem_RuntimeGenerated_" + Guid.NewGuid().ToString("N"),
                syntaxTrees: new[] { syntaxTree },
                references: References.Value,
                options: new CSharpCompilationOptions(
                    OutputKind.DynamicallyLinkedLibrary,
                    optimizationLevel: OptimizationLevel.Release,
                    concurrentBuild: true));

            using (var stream = new MemoryStream())
            {
                var emitResult = compilation.Emit(stream);
                if (!emitResult.Success)
                {
                    var errors = emitResult.Diagnostics
                        .Where(d => d.Severity == DiagnosticSeverity.Error)
                        .Select(d => d.ToString());

                    throw new InvalidOperationException(
                        "Runtime C# compilation failed:" +
                        Environment.NewLine +
                        string.Join(Environment.NewLine, errors));
                }

                stream.Position = 0;
                return AssemblyLoadContext.Default.LoadFromStream(stream);
            }
        }

        private static MetadataReference[] BuildReferences()
        {
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // Include the complete target-framework reference set. This is more
            // reliable than relying only on assemblies already touched by the app.
            var trustedAssemblies = AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") as string;
            if (!string.IsNullOrEmpty(trustedAssemblies))
            {
                foreach (var path in trustedAssemblies.Split(Path.PathSeparator))
                {
                    if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
                        paths.Add(path);
                }
            }

            // Include application, plugin and library assemblies currently loaded.
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (assembly.IsDynamic)
                    continue;

                try
                {
                    var location = assembly.Location;
                    if (!string.IsNullOrWhiteSpace(location) && File.Exists(location))
                        paths.Add(location);
                }
                catch
                {
                    // Some runtime assemblies intentionally do not expose a path.
                }
            }

            return paths
                .Select(MetadataReference.CreateFromFile)
                .ToArray();
        }
    }
}
