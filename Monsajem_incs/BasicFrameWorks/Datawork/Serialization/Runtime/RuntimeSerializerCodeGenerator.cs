using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using Microsoft.CodeAnalysis.CSharp;
using Monsajem_Incs.Serialization;

namespace Monsajem_Incs.Serialization.Runtime
{
    internal static class RuntimeSerializerCodeGenerator
    {
        public static RuntimeCompiledCodec Compile(Type rootType)
        {
            var generator = new Generator(rootType);
            var assembly = RuntimeCompiler.CompileSource(generator.Generate());
            var generatedType = assembly.GetType(
                "Monsajem_Incs.Serialization.RuntimeGenerated." + generator.GeneratedTypeName,
                throwOnError: true);

            const BindingFlags flags = BindingFlags.Public | BindingFlags.Static;
            var serialize = (Func<object, Action<Type>, byte[]>)
                generatedType.GetMethod("Serialize", flags).CreateDelegate(typeof(Func<object, Action<Type>, byte[]>));
            var deserialize = (Func<byte[], int, Action<Type>, RuntimeDeserializeResult>)
                generatedType.GetMethod("Deserialize", flags).CreateDelegate(
                    typeof(Func<byte[], int, Action<Type>, RuntimeDeserializeResult>));
            var writeBody = (RuntimeWriteBody)
                generatedType.GetMethod("WriteBody", flags).CreateDelegate(typeof(RuntimeWriteBody));
            var readNew = (RuntimeReadNew)
                generatedType.GetMethod("ReadNew", flags).CreateDelegate(typeof(RuntimeReadNew));
            var readValue = (RuntimeReadValue)
                generatedType.GetMethod("ReadValue", flags).CreateDelegate(typeof(RuntimeReadValue));

            return new RuntimeCompiledCodec(serialize, deserialize, writeBody, readNew, readValue);
        }

        private sealed class Generator
        {
            private readonly Type _rootType;
            private readonly Dictionary<Type, TypePlan> _plansByType = new Dictionary<Type, TypePlan>();
            private readonly List<TypePlan> _plans = new List<TypePlan>();
            private readonly List<FieldPlan> _fields = new List<FieldPlan>();

            public Generator(Type rootType)
            {
                _rootType = rootType ?? throw new ArgumentNullException(nameof(rootType));
                AddType(rootType);
                GeneratedTypeName = "RuntimeSerializer_" + Guid.NewGuid().ToString("N");
            }

            public string GeneratedTypeName { get; }

            public string Generate()
            {
                var code = new StringBuilder(32768);
                code.AppendLine("using System;");
                code.AppendLine("using System.Collections.Generic;");
                code.AppendLine("using System.IO;");
                code.AppendLine("using Monsajem_Incs.Serialization;");
                code.AppendLine("using Monsajem_Incs.Serialization.Runtime;");
                code.AppendLine("namespace Monsajem_Incs.Serialization.RuntimeGenerated");
                code.AppendLine("{");
                code.Append("public static class ").Append(GeneratedTypeName).AppendLine();
                code.AppendLine("{");

                EmitFieldAccessors(code);
                EmitEntryPoints(code);

                foreach (var plan in _plans)
                    EmitPlanMethods(code, plan);

                code.AppendLine("}");
                code.AppendLine("}");
                return code.ToString();
            }

            private void AddType(Type type)
            {
                if (_plansByType.ContainsKey(type))
                    return;

                ValidateType(type);

                var plan = new TypePlan(type, _plans.Count);
                _plansByType.Add(type, plan);
                _plans.Add(plan);

                if (IsScalar(type) || type == typeof(string) || type.IsInterface || type.IsAbstract)
                    return;

                if (type.IsEnum)
                {
                    AddType(Enum.GetUnderlyingType(type));
                    return;
                }

                var nullableType = Nullable.GetUnderlyingType(type);
                if (nullableType != null)
                {
                    AddType(nullableType);
                    return;
                }

                if (type.IsArray)
                {
                    AddType(type.GetElementType());
                    return;
                }

                if (IsList(type))
                {
                    AddType(type.GetGenericArguments()[0]);
                    return;
                }

                if (type == typeof(object))
                    return;

                var serializableInterface = FindSerializableInterface(type);
                if (serializableInterface != null)
                {
                    plan.SerializableDataType = serializableInterface.GetGenericArguments()[0];
                    AddType(plan.SerializableDataType);
                    return;
                }

                foreach (var field in GetSerializableFields(type))
                {
                    ValidateType(field.FieldType);
                    AddType(field.FieldType);

                    var fieldPlan = new FieldPlan(_fields.Count, field);
                    plan.Fields.Add(fieldPlan);
                    _fields.Add(fieldPlan);
                }
            }

            private static void ValidateType(Type type)
            {
                if (type == null)
                    throw new NotSupportedException("A field with an unresolved type cannot be serialized.");
                if (type.ContainsGenericParameters || type.IsGenericParameter)
                    throw new NotSupportedException("Open generic types are not supported: " + type);
                if (type.IsPointer || type.IsByRef || type.IsByRefLike || type == typeof(void))
                    throw new NotSupportedException("Pointer, by-reference and byref-like types are not supported: " + type);
                if (typeof(Delegate).IsAssignableFrom(type))
                    throw new NotSupportedException("Delegate serialization is intentionally not enabled in the runtime serializer.");
                if (!type.IsVisible)
                    throw new NotSupportedException("Runtime C# generation requires a publicly visible type: " + type);
                if (type.IsArray && type.GetArrayRank() != 1)
                    throw new NotSupportedException("Only zero-based, one-dimensional arrays are currently supported: " + type);
                if (type.IsNested && type.IsGenericType)
                    throw new NotSupportedException("Nested generic types are not supported by generated source: " + type);
            }

            private static bool IsList(Type type) =>
                type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>);

            private static Type FindSerializableInterface(Type type) =>
                type.GetInterfaces().FirstOrDefault(
                    i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(ISerializable<>));

            private static FieldInfo[] GetSerializableFields(Type type)
            {
                var fields = new List<FieldInfo>();
                for (var current = type; current != null && current != typeof(object); current = current.BaseType)
                {
                    fields.AddRange(current.GetFields(
                        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                        .Where(f =>
                            !f.IsStatic &&
                            !f.IsLiteral &&
                            !f.IsDefined(typeof(System.NonSerializedAttribute), false) &&
                            !f.IsDefined(typeof(Monsajem_Incs.Serialization.NonSerializedAttribute), false)));
                }

                return fields
                    .OrderBy(f => f.Name + f.DeclaringType.FullName, StringComparer.Ordinal)
                    .ToArray();
            }

            private static bool IsScalar(Type type)
            {
                return type == typeof(bool) || type == typeof(byte) || type == typeof(sbyte) ||
                       type == typeof(short) || type == typeof(ushort) || type == typeof(int) ||
                       type == typeof(uint) || type == typeof(long) || type == typeof(ulong) ||
                       type == typeof(char) || type == typeof(float) || type == typeof(double) ||
                       type == typeof(decimal) || type == typeof(Guid) || type == typeof(DateTime) ||
                       type == typeof(TimeSpan) || type == typeof(DateTimeOffset);
            }

            private static string GetTypeName(Type type)
            {
                if (type.IsArray)
                    return GetTypeName(type.GetElementType()) + "[]";

                if (type.IsGenericType)
                {
                    var definition = type.GetGenericTypeDefinition();
                    var fullName = definition.FullName;
                    var tick = fullName.IndexOf((char)96);
                    if (tick >= 0)
                        fullName = fullName.Substring(0, tick);

                    return "global::" + fullName.Replace('+', '.') + "<" +
                           string.Join(", ", type.GetGenericArguments().Select(GetTypeName)) + ">";
                }

                return "global::" + type.FullName.Replace('+', '.');
            }

            private static string Identifier(string name)
            {
                return SyntaxFacts.GetKeywordKind(name) == SyntaxKind.None ? name : "@" + name;
            }

            private static string Literal(string value)
            {
                return "\"" + value
                    .Replace("\\", "\\\\")
                    .Replace("\"", "\\\"")
                    .Replace("\r", "\\r")
                    .Replace("\n", "\\n")
                    .Replace("\t", "\\t") + "\"";
            }

            private void EmitFieldAccessors(StringBuilder code)
            {
                foreach (var field in _fields)
                {
                    var needsGetter = !field.Field.IsPublic;
                    var needsSetter = !field.Field.IsPublic || field.Field.IsInitOnly || field.Field.DeclaringType.IsValueType;
                    if (!needsGetter && !needsSetter)
                        continue;

                    var fieldType = GetTypeName(field.Field.FieldType);
                    var ownerType = GetTypeName(field.Field.DeclaringType);
                    var declaringName = Literal(field.Field.DeclaringType.AssemblyQualifiedName);
                    var fieldName = Literal(field.Field.Name);

                    if (needsGetter)
                    {
                        code.Append("private static readonly global::System.Func<object, ").Append(fieldType)
                            .Append("> __get_").Append(field.Index)
                            .Append(" = global::Monsajem_Incs.Serialization.Runtime.RuntimeFieldAccess.CreateGetter<")
                            .Append(fieldType).Append(">(typeof(").Append(ownerType).Append("), ")
                            .Append(fieldName).Append(", ").Append(declaringName).AppendLine(");");
                    }

                    if (needsSetter)
                    {
                        code.Append("private static readonly global::System.Action<object, ").Append(fieldType)
                            .Append("> __set_").Append(field.Index)
                            .Append(" = global::Monsajem_Incs.Serialization.Runtime.RuntimeFieldAccess.CreateSetter<")
                            .Append(fieldType).Append(">(typeof(").Append(ownerType).Append("), ")
                            .Append(fieldName).Append(", ").Append(declaringName).AppendLine(");");
                    }
                }
            }

            private void EmitEntryPoints(StringBuilder code)
            {
                var root = _plansByType[_rootType];
                var rootName = GetTypeName(_rootType);

                code.AppendLine("public static byte[] Serialize(object value, global::System.Action<global::System.Type> trustToType)");
                code.AppendLine("{");
                code.AppendLine("var writer = new global::Monsajem_Incs.Serialization.Runtime.RuntimeWriter();");
                code.Append("Write_").Append(root.Id).Append("(writer, (").Append(rootName).AppendLine(")value, trustToType);");
                code.AppendLine("return writer.ToArray();");
                code.AppendLine("}");

                code.AppendLine("public static global::Monsajem_Incs.Serialization.Runtime.RuntimeDeserializeResult Deserialize(byte[] data, int offset, global::System.Action<global::System.Type> trustToType)");
                code.AppendLine("{");
                code.AppendLine("var reader = new global::Monsajem_Incs.Serialization.Runtime.RuntimeReader(data, offset);");
                code.Append("object value = Read_").Append(root.Id).AppendLine("(reader, trustToType);");
                code.AppendLine("return new global::Monsajem_Incs.Serialization.Runtime.RuntimeDeserializeResult(value, reader.Position);");
                code.AppendLine("}");

                code.AppendLine("public static void WriteBody(global::Monsajem_Incs.Serialization.Runtime.RuntimeWriter writer, object instance, global::System.Action<global::System.Type> trustToType)");
                code.AppendLine("{");
                code.Append("WriteBody_").Append(root.Id).Append("(writer, (").Append(rootName).AppendLine(")instance, trustToType);");
                code.AppendLine("}");

                code.AppendLine("public static object ReadNew(global::Monsajem_Incs.Serialization.Runtime.RuntimeReader reader, int referenceId, global::System.Action<global::System.Type> trustToType)");
                code.AppendLine("{");
                code.Append("return ReadNew_").Append(root.Id).AppendLine("(reader, referenceId, trustToType);");
                code.AppendLine("}");

                code.AppendLine("public static object ReadValue(global::Monsajem_Incs.Serialization.Runtime.RuntimeReader reader, global::System.Action<global::System.Type> trustToType)");
                code.AppendLine("{");
                code.Append("return ReadValue_").Append(root.Id).AppendLine("(reader, trustToType);");
                code.AppendLine("}");
            }

            private void EmitPlanMethods(StringBuilder code, TypePlan plan)
            {
                EmitWriteMethod(code, plan);
                EmitReadMethod(code, plan);
                EmitWriteBodyMethod(code, plan);
                EmitReadNewMethod(code, plan);
                EmitReadValueMethod(code, plan);
                EmitReadBodyMethod(code, plan);
            }

            private void EmitWriteMethod(StringBuilder code, TypePlan plan)
            {
                var type = plan.Type;
                var typeName = GetTypeName(type);

                code.Append("private static void Write_").Append(plan.Id)
                    .Append("(global::Monsajem_Incs.Serialization.Runtime.RuntimeWriter writer, ")
                    .Append(typeName)
                    .AppendLine(" value, global::System.Action<global::System.Type> trustToType)");
                code.AppendLine("{");

                if (type == typeof(string) || IsScalar(type) || type.IsEnum || Nullable.GetUnderlyingType(type) != null)
                {
                    code.Append("WriteBody_").Append(plan.Id).AppendLine("(writer, value, trustToType);");
                }
                else if (type.IsInterface || type.IsAbstract)
                {
                    code.Append("global::Monsajem_Incs.Serialization.Runtime.RuntimeSerializationRuntime.WriteDynamic(writer, value, typeof(")
                        .Append(typeName).AppendLine("), trustToType);");
                }
                else if (type.IsValueType)
                {
                    code.Append("WriteBody_").Append(plan.Id).AppendLine("(writer, value, trustToType);");
                }
                else
                {
                    code.AppendLine("if (value == null)");
                    code.AppendLine("{");
                    code.AppendLine("writer.WriteNullReference();");
                    code.AppendLine("return;");
                    code.AppendLine("}");

                    if (typeof(IWhenCanSerialize).IsAssignableFrom(type))
                    {
                        code.AppendLine("if (value is global::Monsajem_Incs.Serialization.IWhenCanSerialize conditional && !conditional.CanSerialize)");
                        code.AppendLine("{");
                        code.AppendLine("writer.WriteNullReference();");
                        code.AppendLine("return;");
                        code.AppendLine("}");
                    }

                    code.Append("if (value.GetType() != typeof(").Append(typeName).AppendLine("))");
                    code.AppendLine("{");
                    code.Append("global::Monsajem_Incs.Serialization.Runtime.RuntimeSerializationRuntime.WriteDynamic(writer, value, typeof(")
                        .Append(typeName).AppendLine("), trustToType);");
                    code.AppendLine("return;");
                    code.AppendLine("}");

                    code.AppendLine("if (!writer.BeginReference(value)) return;");
                    code.Append("WriteBody_").Append(plan.Id).AppendLine("(writer, value, trustToType);");
                }

                code.AppendLine("}");
            }

            private void EmitReadMethod(StringBuilder code, TypePlan plan)
            {
                var type = plan.Type;
                var typeName = GetTypeName(type);

                code.Append("private static ").Append(typeName).Append(" Read_").Append(plan.Id)
                    .AppendLine("(global::Monsajem_Incs.Serialization.Runtime.RuntimeReader reader, global::System.Action<global::System.Type> trustToType)");
                code.AppendLine("{");

                if (type == typeof(string) || IsScalar(type) || type.IsEnum ||
                    Nullable.GetUnderlyingType(type) != null || type.IsValueType)
                {
                    code.Append("return (").Append(typeName).Append(")ReadValue_")
                        .Append(plan.Id).AppendLine("(reader, trustToType);");
                }
                else if (type.IsInterface || type.IsAbstract)
                {
                    code.Append("return (").Append(typeName)
                        .Append(")global::Monsajem_Incs.Serialization.Runtime.RuntimeSerializationRuntime.ReadDynamic(reader, typeof(")
                        .Append(typeName).AppendLine("), trustToType);");
                }
                else
                {
                    code.AppendLine("var token = reader.ReadReferenceToken();");
                    code.AppendLine("switch (token.Kind)");
                    code.AppendLine("{");
                    code.AppendLine("case 0: return default;");
                    code.Append("case 2: return (").Append(typeName).AppendLine(")reader.GetReference(token.Id);");
                    code.AppendLine("case 3:");
                    code.AppendLine("case 4:");
                    code.Append("return (").Append(typeName)
                        .Append(")global::Monsajem_Incs.Serialization.Runtime.RuntimeSerializationRuntime.ReadDynamicAfterToken(reader, token, typeof(")
                        .Append(typeName).AppendLine("), trustToType);");
                    code.AppendLine("case 1:");
                    code.Append("return (").Append(typeName).Append(")ReadNew_")
                        .Append(plan.Id).AppendLine("(reader, token.Id, trustToType);");
                    code.AppendLine("default: throw new global::System.IO.InvalidDataException(\"Invalid object marker.\");");
                    code.AppendLine("}");
                }

                code.AppendLine("}");
            }

            private void EmitWriteBodyMethod(StringBuilder code, TypePlan plan)
            {
                var type = plan.Type;
                var typeName = GetTypeName(type);

                code.Append("private static void WriteBody_").Append(plan.Id)
                    .Append("(global::Monsajem_Incs.Serialization.Runtime.RuntimeWriter writer, ")
                    .Append(typeName)
                    .AppendLine(" value, global::System.Action<global::System.Type> trustToType)");
                code.AppendLine("{");

                if (type == typeof(string))
                {
                    code.AppendLine("writer.WriteString(value);");
                }
                else if (IsScalar(type))
                {
                    EmitWriteScalar(code, type, "value");
                }
                else if (type.IsEnum)
                {
                    var underlying = Enum.GetUnderlyingType(type);
                    code.Append("Write_").Append(_plansByType[underlying].Id)
                        .Append("(writer, (").Append(GetTypeName(underlying)).AppendLine(")value, trustToType);");
                }
                else if (Nullable.GetUnderlyingType(type) != null)
                {
                    var inner = Nullable.GetUnderlyingType(type);
                    code.AppendLine("writer.WriteBoolean(value.HasValue);");
                    code.AppendLine("if (value.HasValue)");
                    code.AppendLine("{");
                    code.Append("Write_").Append(_plansByType[inner].Id).AppendLine("(writer, value.Value, trustToType);");
                    code.AppendLine("}");
                }
                else if (type.IsArray)
                {
                    var elementType = type.GetElementType();
                    code.AppendLine("writer.WriteLength(value.Length);");
                    if (elementType == typeof(byte))
                        code.AppendLine("writer.WriteRawBytes(value);");
                    else
                    {
                        code.AppendLine("for (int i = 0; i < value.Length; i++)");
                        code.AppendLine("{");
                        code.Append("Write_").Append(_plansByType[elementType].Id).AppendLine("(writer, value[i], trustToType);");
                        code.AppendLine("}");
                    }
                }
                else if (IsList(type))
                {
                    var elementType = type.GetGenericArguments()[0];
                    code.AppendLine("writer.WriteLength(value.Count);");
                    code.AppendLine("for (int i = 0; i < value.Count; i++)");
                    code.AppendLine("{");
                    code.Append("Write_").Append(_plansByType[elementType].Id).AppendLine("(writer, value[i], trustToType);");
                    code.AppendLine("}");
                }
                else if (type.IsInterface || type.IsAbstract)
                {
                    code.AppendLine("throw new global::System.InvalidOperationException(\"An abstract type has no object body.\");");
                }
                else if (FindSerializableInterface(type) != null)
                {
                    var serializable = FindSerializableInterface(type);
                    var dataType = serializable.GetGenericArguments()[0];
                    code.Append("var data = ((").Append(GetTypeName(serializable)).AppendLine(")value).GetData();");
                    code.Append("Write_").Append(_plansByType[dataType].Id).AppendLine("(writer, data, trustToType);");
                }
                else
                {
                    if (!type.IsValueType && typeof(IPreSerialize).IsAssignableFrom(type))
                        code.AppendLine("((global::Monsajem_Incs.Serialization.IPreSerialize)value).PreSerialize();");

                    if (type.IsValueType && typeof(IWhenCanSerialize).IsAssignableFrom(type))
                    {
                        code.AppendLine("var conditional = (global::Monsajem_Incs.Serialization.IWhenCanSerialize)(object)value;");
                        code.AppendLine("writer.WriteBoolean(conditional.CanSerialize);");
                        code.AppendLine("if (!conditional.CanSerialize) return;");
                    }

                    foreach (var field in plan.Fields)
                    {
                        if (field.Field.IsPublic)
                            code.Append("var field_").Append(field.Index).Append(" = value.").Append(Identifier(field.Field.Name)).AppendLine(";");
                        else
                            code.Append("var field_").Append(field.Index).Append(" = __get_").Append(field.Index).AppendLine("(value);");

                        code.Append("Write_").Append(_plansByType[field.Field.FieldType].Id)
                            .Append("(writer, field_").Append(field.Index).AppendLine(", trustToType);");
                    }
                }

                code.AppendLine("}");
            }

            private void EmitReadNewMethod(StringBuilder code, TypePlan plan)
            {
                var type = plan.Type;
                var typeName = GetTypeName(type);

                code.Append("private static object ReadNew_").Append(plan.Id)
                    .AppendLine("(global::Monsajem_Incs.Serialization.Runtime.RuntimeReader reader, int referenceId, global::System.Action<global::System.Type> trustToType)");
                code.AppendLine("{");

                if (type == typeof(string))
                {
                    code.AppendLine("var value = reader.ReadString();");
                    code.AppendLine("if (value == null) throw new global::System.IO.InvalidDataException(\"Null string used as a dynamic reference.\");");
                    code.AppendLine("reader.RegisterReference(referenceId, value);");
                    code.AppendLine("return value;");
                }
                else if (type.IsArray)
                {
                    var elementType = type.GetElementType();
                    code.AppendLine("var length = reader.ReadLength();");
                    code.Append("var value = new ").Append(GetTypeName(elementType)).AppendLine("[length];");
                    code.AppendLine("reader.RegisterReference(referenceId, value);");
                    if (elementType == typeof(byte))
                        code.AppendLine("reader.ReadRawBytes(value);");
                    else
                    {
                        code.AppendLine("for (int i = 0; i < length; i++)");
                        code.AppendLine("{");
                        code.Append("value[i] = (").Append(GetTypeName(elementType)).Append(")Read_")
                            .Append(_plansByType[elementType].Id).AppendLine("(reader, trustToType);");
                        code.AppendLine("}");
                    }
                    code.AppendLine("return value;");
                }
                else if (IsList(type))
                {
                    var elementType = type.GetGenericArguments()[0];
                    code.AppendLine("var length = reader.ReadLength();");
                    code.Append("var value = new ").Append(typeName).AppendLine("(length);");
                    code.AppendLine("reader.RegisterReference(referenceId, value);");
                    code.AppendLine("for (int i = 0; i < length; i++)");
                    code.AppendLine("{");
                    code.Append("value.Add((").Append(GetTypeName(elementType)).Append(")Read_")
                        .Append(_plansByType[elementType].Id).AppendLine("(reader, trustToType));");
                    code.AppendLine("}");
                    code.AppendLine("return value;");
                }
                else if (type.IsClass && !type.IsAbstract)
                {
                    code.Append("var instance = global::Monsajem_Incs.Serialization.Runtime.RuntimeObjectFactory.Create(typeof(")
                        .Append(typeName).AppendLine("));");
                    code.AppendLine("reader.RegisterReference(referenceId, instance);");
                    code.Append("return ReadBody_").Append(plan.Id).AppendLine("(reader, instance, trustToType);");
                }
                else
                {
                    code.AppendLine("throw new global::System.IO.InvalidDataException(\"This type cannot be read as a reference definition.\");");
                }

                code.AppendLine("}");
            }

            private void EmitReadValueMethod(StringBuilder code, TypePlan plan)
            {
                var type = plan.Type;
                var typeName = GetTypeName(type);

                code.Append("private static object ReadValue_").Append(plan.Id)
                    .AppendLine("(global::Monsajem_Incs.Serialization.Runtime.RuntimeReader reader, global::System.Action<global::System.Type> trustToType)");
                code.AppendLine("{");

                if (type == typeof(string))
                {
                    code.AppendLine("return reader.ReadString();");
                }
                else if (IsScalar(type))
                {
                    EmitReadScalar(code, type);
                }
                else if (type.IsEnum)
                {
                    var underlying = Enum.GetUnderlyingType(type);
                    code.Append("return (object)(").Append(typeName).Append(")Read_")
                        .Append(_plansByType[underlying].Id).AppendLine("(reader, trustToType);");
                }
                else if (Nullable.GetUnderlyingType(type) != null)
                {
                    var inner = Nullable.GetUnderlyingType(type);
                    code.AppendLine("if (!reader.ReadBoolean()) return null;");
                    code.Append("return (object)new ").Append(typeName).Append("((")
                        .Append(GetTypeName(inner)).Append(")Read_").Append(_plansByType[inner].Id)
                        .AppendLine("(reader, trustToType));");
                }
                else if (type.IsValueType)
                {
                    code.Append("var instance = global::Monsajem_Incs.Serialization.Runtime.RuntimeObjectFactory.Create(typeof(")
                        .Append(typeName).AppendLine("));");
                    code.Append("return ReadBody_").Append(plan.Id).AppendLine("(reader, instance, trustToType);");
                }
                else
                {
                    code.AppendLine("throw new global::System.IO.InvalidDataException(\"A reference type cannot use a value-definition marker.\");");
                }

                code.AppendLine("}");
            }

            private void EmitReadBodyMethod(StringBuilder code, TypePlan plan)
            {
                var type = plan.Type;

                code.Append("private static object ReadBody_").Append(plan.Id)
                    .AppendLine("(global::Monsajem_Incs.Serialization.Runtime.RuntimeReader reader, object instance, global::System.Action<global::System.Type> trustToType)");
                code.AppendLine("{");

                if (type == typeof(string) || IsScalar(type) || type.IsEnum)
                {
                    code.AppendLine("throw new global::System.InvalidOperationException(\"Scalar types do not have mutable object bodies.\");");
                }
                else if (Nullable.GetUnderlyingType(type) != null)
                {
                    code.AppendLine("throw new global::System.InvalidOperationException(\"Nullable values do not have mutable object bodies.\");");
                }
                else if (type.IsArray || IsList(type))
                {
                    code.AppendLine("throw new global::System.InvalidOperationException(\"Collections are populated by their ReadNew method.\");");
                }
                else if (type.IsInterface || type.IsAbstract)
                {
                    code.AppendLine("throw new global::System.InvalidOperationException(\"An abstract type has no object body.\");");
                }
                else if (FindSerializableInterface(type) != null)
                {
                    var serializable = FindSerializableInterface(type);
                    var dataType = serializable.GetGenericArguments()[0];
                    code.Append("var data = (").Append(GetTypeName(dataType)).Append(")Read_")
                        .Append(_plansByType[dataType].Id).AppendLine("(reader, trustToType);");
                    code.Append("((").Append(GetTypeName(serializable)).AppendLine(")instance).SetData(data);");
                    if (typeof(IAfterDeserialize).IsAssignableFrom(type))
                        code.AppendLine("((global::Monsajem_Incs.Serialization.IAfterDeserialize)instance).AfterDeserialize();");
                    code.AppendLine("return instance;");
                }
                else
                {
                    if (type.IsValueType && typeof(IWhenCanSerialize).IsAssignableFrom(type))
                        code.AppendLine("if (!reader.ReadBoolean()) return instance;");

                    foreach (var field in plan.Fields)
                    {
                        code.Append("var field_").Append(field.Index).Append(" = (")
                            .Append(GetTypeName(field.Field.FieldType)).Append(")Read_")
                            .Append(_plansByType[field.Field.FieldType].Id).AppendLine("(reader, trustToType);");

                        if (!type.IsValueType && field.Field.IsPublic && !field.Field.IsInitOnly)
                            code.Append("((").Append(GetTypeName(type)).Append(")instance).").Append(Identifier(field.Field.Name))
                                .Append(" = field_").Append(field.Index).AppendLine(";");
                        else
                            code.Append("__set_").Append(field.Index).Append("(instance, field_")
                                .Append(field.Index).AppendLine(");");
                    }

                    if (!type.IsValueType && typeof(IAfterDeserialize).IsAssignableFrom(type))
                        code.AppendLine("((global::Monsajem_Incs.Serialization.IAfterDeserialize)instance).AfterDeserialize();");

                    code.AppendLine("return instance;");
                }

                code.AppendLine("}");
            }

            private static void EmitWriteScalar(StringBuilder code, Type type, string value)
            {
                var method = type == typeof(bool) ? "WriteBoolean" :
                    type == typeof(byte) ? "WriteByte" :
                    type == typeof(sbyte) ? "WriteByte" :
                    type == typeof(short) ? "WriteInt16" :
                    type == typeof(ushort) || type == typeof(char) ? "WriteUInt16" :
                    type == typeof(int) ? "WriteInt32" :
                    type == typeof(uint) ? "WriteUInt32" :
                    type == typeof(long) ? "WriteInt64" :
                    type == typeof(ulong) ? "WriteUInt64" :
                    type == typeof(float) ? "WriteSingle" :
                    type == typeof(double) ? "WriteDouble" :
                    type == typeof(decimal) ? "WriteDecimal" :
                    type == typeof(Guid) ? "WriteGuid" :
                    type == typeof(DateTime) ? "WriteDateTime" :
                    type == typeof(TimeSpan) ? "WriteTimeSpan" :
                    type == typeof(DateTimeOffset) ? "WriteDateTimeOffset" :
                    throw new NotSupportedException("Unsupported scalar: " + type);

                if (type == typeof(sbyte))
                    code.Append("writer.").Append(method).Append("(unchecked((byte)").Append(value).AppendLine("));");
                else if (type == typeof(char))
                    code.Append("writer.").Append(method).Append("((ushort)").Append(value).AppendLine(");");
                else
                    code.Append("writer.").Append(method).Append("(").Append(value).AppendLine(");");
            }

            private static void EmitReadScalar(StringBuilder code, Type type)
            {
                var method = type == typeof(bool) ? "ReadBoolean" :
                    type == typeof(byte) || type == typeof(sbyte) ? "ReadByte" :
                    type == typeof(short) ? "ReadInt16" :
                    type == typeof(ushort) || type == typeof(char) ? "ReadUInt16" :
                    type == typeof(int) ? "ReadInt32" :
                    type == typeof(uint) ? "ReadUInt32" :
                    type == typeof(long) ? "ReadInt64" :
                    type == typeof(ulong) ? "ReadUInt64" :
                    type == typeof(float) ? "ReadSingle" :
                    type == typeof(double) ? "ReadDouble" :
                    type == typeof(decimal) ? "ReadDecimal" :
                    type == typeof(Guid) ? "ReadGuid" :
                    type == typeof(DateTime) ? "ReadDateTime" :
                    type == typeof(TimeSpan) ? "ReadTimeSpan" :
                    type == typeof(DateTimeOffset) ? "ReadDateTimeOffset" :
                    throw new NotSupportedException("Unsupported scalar: " + type);

                if (type == typeof(sbyte))
                    code.AppendLine("return unchecked((sbyte)reader.ReadByte());");
                else if (type == typeof(char))
                    code.AppendLine("return (char)reader.ReadUInt16();");
                else
                    code.Append("return reader.").Append(method).AppendLine("();");
            }

            private sealed class TypePlan
            {
                public TypePlan(Type type, int id)
                {
                    Type = type;
                    Id = id;
                }

                public Type Type { get; }
                public int Id { get; }
                public Type SerializableDataType { get; set; }
                public List<FieldPlan> Fields { get; } = new List<FieldPlan>();
            }

            private sealed class FieldPlan
            {
                public FieldPlan(int index, FieldInfo field)
                {
                    Index = index;
                    Field = field;
                }

                public int Index { get; }
                public FieldInfo Field { get; }
            }
        }
    }
}
