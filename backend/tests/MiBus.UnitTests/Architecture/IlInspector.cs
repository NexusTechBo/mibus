using System.Reflection;
using System.Reflection.Emit;

namespace MiBus.UnitTests.Architecture;

internal static class IlInspector
{
    private const BindingFlags AllDeclared =
        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    private static readonly Dictionary<short, OpCode> OpCodesByValue = typeof(OpCodes)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Select(field => (OpCode)field.GetValue(null)!)
        .GroupBy(opCode => opCode.Value)
        .ToDictionary(group => group.Key, group => group.First());

    public static IEnumerable<MethodBase> MethodsOf(Type type) =>
        type.GetMethods(AllDeclared).Cast<MethodBase>().Concat(type.GetConstructors(AllDeclared));

    public static Type OwnerOf(Type type)
    {
        while (type.DeclaringType is not null)
        {
            type = type.DeclaringType;
        }

        return type;
    }

    public static IEnumerable<Type> TypesOf(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException error)
        {
            return error.Types.OfType<Type>();
        }
    }

    public static IEnumerable<MemberInfo> ReferencedMembers(MethodBase method)
    {
        byte[]? il;
        try
        {
            il = method.GetMethodBody()?.GetILAsByteArray();
        }
        catch (InvalidOperationException)
        {
            il = null;
        }

        if (il is null)
        {
            yield break;
        }

        var typeArguments = method.DeclaringType is { IsGenericType: true } declaring ? declaring.GetGenericArguments() : null;
        var methodArguments = method is MethodInfo { IsGenericMethod: true } ? method.GetGenericArguments() : null;
        var position = 0;
        while (position < il.Length)
        {
            OpCode opCode;
            if (il[position] == 0xFE && position + 1 < il.Length)
            {
                opCode = OpCodesByValue[unchecked((short)(0xFE00 | il[position + 1]))];
                position += 2;
            }
            else
            {
                opCode = OpCodesByValue[il[position]];
                position += 1;
            }

            if (opCode.OperandType is OperandType.InlineMethod or OperandType.InlineField
                or OperandType.InlineType or OperandType.InlineTok)
            {
                var token = BitConverter.ToInt32(il, position);
                var member = TryResolve(method.Module, token, typeArguments, methodArguments);
                if (member is not null)
                {
                    yield return member;
                }
            }

            position += OperandSize(opCode, il, position);
        }
    }

    public static bool Mentions(MemberInfo member, Func<Type, bool> isForbidden) => member switch
    {
        Type type => Mentions(type, isForbidden),
        FieldInfo field => Mentions(field.FieldType, isForbidden) || Mentions(field.DeclaringType, isForbidden),
        MethodBase method => Mentions(method.DeclaringType, isForbidden)
            || (method is MethodInfo info && Mentions(info.ReturnType, isForbidden))
            || (method is MethodInfo { IsGenericMethod: true } && method.GetGenericArguments().Any(t => Mentions(t, isForbidden)))
            || method.GetParameters().Any(parameter => Mentions(parameter.ParameterType, isForbidden)),
        _ => false,
    };

    public static bool Mentions(Type? type, Func<Type, bool> isForbidden)
    {
        if (type is null)
        {
            return false;
        }

        if (type.HasElementType)
        {
            return Mentions(type.GetElementType(), isForbidden);
        }

        if (isForbidden(type))
        {
            return true;
        }

        return type.IsGenericType && !type.IsGenericTypeDefinition && type.GetGenericArguments().Any(t => Mentions(t, isForbidden));
    }

    private static MemberInfo? TryResolve(Module module, int token, Type[]? typeArguments, Type[]? methodArguments)
    {
        try
        {
            return module.ResolveMember(token, typeArguments, methodArguments);
        }
        catch (Exception error) when (error is ArgumentException or BadImageFormatException or TypeLoadException
            or FileNotFoundException or MissingMemberException)
        {
            return null;
        }
    }

    private static int OperandSize(OpCode opCode, byte[] il, int position) => opCode.OperandType switch
    {
        OperandType.InlineNone => 0,
        OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
        OperandType.InlineVar => 2,
        OperandType.InlineI8 or OperandType.InlineR => 8,
        OperandType.InlineSwitch => 4 + (4 * BitConverter.ToInt32(il, position)),
        _ => 4,
    };
}
