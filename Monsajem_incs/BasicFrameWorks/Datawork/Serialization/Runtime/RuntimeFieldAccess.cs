using System;
using System.Reflection;
using System.Reflection.Emit;

namespace Monsajem_Incs.Serialization.Runtime
{
    /// <summary>
    /// Creates strongly typed field accessors once, during serializer compilation.
    /// The generated serializer calls these cached delegates instead of using
    /// FieldInfo.GetValue/SetValue for every field access.
    /// </summary>
    public static class RuntimeFieldAccess
    {
        public static Func<object, TField> CreateGetter<TField>(
            Type ownerType,
            string fieldName,
            string declaringTypeName)
        {
            var field = FindField(ownerType, fieldName, declaringTypeName);
            if (field.FieldType != typeof(TField))
                throw new InvalidOperationException("Generated field type no longer matches runtime metadata.");

            var method = new DynamicMethod(
                "RuntimeFieldGet_" + field.Name,
                typeof(TField),
                new[] { typeof(object) },
                typeof(RuntimeFieldAccess).Module,
                true);

            var il = method.GetILGenerator();
            il.Emit(OpCodes.Ldarg_0);
            EmitOwnerCast(il, field.DeclaringType);
            il.Emit(OpCodes.Ldfld, field);
            il.Emit(OpCodes.Ret);

            return (Func<object, TField>)method.CreateDelegate(typeof(Func<object, TField>));
        }

        public static Action<object, TField> CreateSetter<TField>(
            Type ownerType,
            string fieldName,
            string declaringTypeName)
        {
            var field = FindField(ownerType, fieldName, declaringTypeName);
            if (field.FieldType != typeof(TField))
                throw new InvalidOperationException("Generated field type no longer matches runtime metadata.");

            // Reflection is retained only for readonly instance fields. Normal fields
            // use a generated, typed setter and avoid boxing the assigned value.
            if (field.IsInitOnly)
                return (instance, value) => field.SetValue(instance, value);

            var method = new DynamicMethod(
                "RuntimeFieldSet_" + field.Name,
                typeof(void),
                new[] { typeof(object), typeof(TField) },
                typeof(RuntimeFieldAccess).Module,
                true);

            var il = method.GetILGenerator();
            il.Emit(OpCodes.Ldarg_0);
            EmitOwnerCast(il, field.DeclaringType);
            il.Emit(OpCodes.Ldarg_1);

            if (field.FieldType.IsValueType)
                il.Emit(OpCodes.Unbox_Any, field.FieldType);
            else
                il.Emit(OpCodes.Castclass, field.FieldType);

            il.Emit(OpCodes.Stfld, field);
            il.Emit(OpCodes.Ret);

            return (Action<object, TField>)method.CreateDelegate(typeof(Action<object, TField>));
        }

        private static void EmitOwnerCast(ILGenerator il, Type declaringType)
        {
            if (declaringType.IsValueType)
                il.Emit(OpCodes.Unbox, declaringType);
            else
                il.Emit(OpCodes.Castclass, declaringType);
        }

        private static FieldInfo FindField(Type ownerType, string fieldName, string declaringTypeName)
        {
            for (var current = ownerType; current != null; current = current.BaseType)
            {
                var fields = current.GetFields(
                    BindingFlags.Instance |
                    BindingFlags.Public |
                    BindingFlags.NonPublic |
                    BindingFlags.DeclaredOnly);

                foreach (var field in fields)
                {
                    if (field.Name == fieldName &&
                        string.Equals(field.DeclaringType.AssemblyQualifiedName, declaringTypeName, StringComparison.Ordinal))
                    {
                        if (field.IsStatic || field.IsLiteral)
                            throw new InvalidOperationException("Static and literal fields cannot be serialized.");

                        return field;
                    }
                }
            }

            throw new MissingFieldException(ownerType.FullName, fieldName);
        }
    }

    public static class RuntimeObjectFactory
    {
        public static object Create(Type type)
        {
            if (type == typeof(object))
                return new object();

            if (type.IsValueType)
                return Activator.CreateInstance(type);

            if (type.IsAbstract || type.IsInterface)
                throw new InvalidOperationException("An abstract type cannot be instantiated directly.");

            return System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(type);
        }
    }
}
