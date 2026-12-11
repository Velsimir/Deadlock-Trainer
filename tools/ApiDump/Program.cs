using System.Reflection;
using System.Text.RegularExpressions;

if (args.Length < 2)
{
    Console.WriteLine("usage: ApiDump <assembly.dll> <type-name-regex> [member-name-regex]");
    return 1;
}

var assembly = Assembly.LoadFrom(args[0]);
var typeFilter = new Regex(args[1], RegexOptions.IgnoreCase);
var memberFilter = args.Length > 2 ? new Regex(args[2], RegexOptions.IgnoreCase) : null;

Type[] types;
try
{
    types = assembly.GetTypes();
}
catch (ReflectionTypeLoadException e)
{
    types = e.Types.Where(t => t != null).ToArray()!;
}

const BindingFlags Flags = BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

foreach (var type in types.Where(t => t.IsPublic || t.IsNestedPublic).Where(t => typeFilter.IsMatch(t.FullName ?? t.Name)).OrderBy(t => t.FullName))
{
    var kind = type.IsEnum ? "enum" : type.IsInterface ? "interface" : type.IsValueType ? "struct" : "class";
    var baseName = type.BaseType != null && type.BaseType != typeof(object) && !type.IsEnum && !type.IsValueType ? " : " + Short(type.BaseType) : "";
    Console.WriteLine($"## {kind} {type.FullName}{baseName}");

    if (type.IsEnum)
    {
        foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.Static))
        {
            if (memberFilter != null && !memberFilter.IsMatch(field.Name)) continue;
            Console.WriteLine($"  {field.Name} = 0x{Convert.ToUInt64(field.GetRawConstantValue()):X}");
        }
        continue;
    }

    foreach (var member in type.GetMembers(Flags).OrderBy(m => m.MemberType).ThenBy(m => m.Name))
    {
        if (memberFilter != null && !memberFilter.IsMatch(member.Name)) continue;
        switch (member)
        {
            case PropertyInfo p:
                Console.WriteLine($"  P {Short(p.PropertyType)} {p.Name} {{{(p.CanRead ? " get;" : "")}{(p.CanWrite ? " set;" : "")} }}");
                break;
            case FieldInfo f:
                Console.WriteLine($"  F {Short(f.FieldType)} {f.Name}");
                break;
            case MethodInfo m when !m.IsSpecialName:
                Console.WriteLine($"  M {(m.IsStatic ? "static " : "")}{Short(m.ReturnType)} {m.Name}({string.Join(", ", m.GetParameters().Select(Param))})");
                break;
            case ConstructorInfo c:
                Console.WriteLine($"  C ({string.Join(", ", c.GetParameters().Select(Param))})");
                break;
            case EventInfo e:
                Console.WriteLine($"  E {Short(e.EventHandlerType!)} {e.Name}");
                break;
        }
    }
}

return 0;

static string Param(ParameterInfo p) => $"{Short(p.ParameterType)} {p.Name}{(p.HasDefaultValue ? " = " + (p.DefaultValue ?? "null") : "")}";

static string Short(Type t)
{
    if (t.IsGenericType)
    {
        var name = t.Name.Split('`')[0];
        return $"{name}<{string.Join(", ", t.GetGenericArguments().Select(Short))}>";
    }
    return t.Name;
}
