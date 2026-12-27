using System.Text;

namespace TernarySim.Toolchain.C;

/// <summary>
/// Describes types for the directive .type, so that the memory view can show a variable the way the program declared it. An array of
/// structs is written once, with the number of its elements in front.
/// </summary>
internal sealed class DataLayout
{
    /// <summary>More than this many groups would only fill the symbol file. The rest is shown as trytes.</summary>
    private const int MostGroups = 20;

    /// <summary>A struct can be inside many others. Each is looked at once.</summary>
    private readonly Dictionary<StructInfo, Groups> _structs = [];

    /// <summary>Values of one kind in a row.</summary>
    private readonly record struct Group(string Kind, int Count, int Size);

    private sealed class Groups
    {
        public List<Group> Items { get; } = [];

        /// <summary>Trytes described so far.</summary>
        public int Size { get; private set; }

        /// <summary>There was no room for more. Everything behind is left out.</summary>
        public bool IsCut { get; private set; }

        public void Add(Group group)
        {
            if (IsCut || group.Size == 0)
            {
                return;
            }
            if (Items.Count > 0 && Items[^1].Kind == group.Kind)
            {
                Items[^1] = new Group(group.Kind, Items[^1].Count + group.Count, Items[^1].Size + group.Size);
            }
            else if (Items.Count < MostGroups - 1)
            {
                Items.Add(group);
            }
            else
            {
                IsCut = true;
                return;
            }
            Size += group.Size;
        }

        public void Add(Groups others, int times)
        {
            if (others is { Items: [Group only], IsCut: false })
            {
                Add(new Group(only.Kind, only.Count * times, only.Size * times));
                return;
            }
            // With two groups or more every round needs room, so the limit ends this soon.
            for (int i = 0; i < times && !IsCut && others.Items.Count > 0; i++)
            {
                foreach (Group group in others.Items)
                {
                    Add(group);
                }
                IsCut |= others.IsCut;
            }
        }
    }

    /// <summary>The operand of .type, or nothing for a type without a size.</summary>
    public string Describe(CType type)
    {
        int repeat = 1;
        while (type is { Kind: TypeKind.Array, Length: > 0 })
        {
            repeat *= type.Length;
            type = type.Element!;
        }
        if (type.Size == 0)
        {
            return "";
        }
        Groups found = Of(type);
        List<Group> groups = [.. found.Items];
        if (found.Size < type.Size)
        {
            groups.Add(new Group("tryte", type.Size - found.Size, type.Size - found.Size));
        }
        StringBuilder text = new();
        // Only an array of structs needs repeating. In all others one group says everything.
        if (repeat > 1 && groups.Count > 1)
        {
            text.Append(repeat);
        }
        else
        {
            groups[0] = groups[0] with { Count = groups[0].Count * repeat };
        }
        foreach (Group group in groups)
        {
            text.Append(text.Length > 0 ? ", " : "").Append(group.Kind);
            if (group.Count > 1)
            {
                text.Append(", ").Append(group.Count);
            }
        }
        return text.ToString();
    }

    private Groups Of(CType type)
    {
        Limits.CheckStack();
        if (type.Kind == TypeKind.Struct && _structs.TryGetValue(type.Struct!, out Groups? known))
        {
            return known;
        }
        Groups groups = new();
        switch (type.Kind)
        {
            case TypeKind.Array when type.Size > 0:
                groups.Add(Of(type.Element!), type.Length);
                break;
            case TypeKind.Array:
                break;
            case TypeKind.Struct:
                if (type.Struct!.IsUnion)
                {
                    // Which member counts is known to the program alone.
                    groups.Add(new Group("tryte", type.Size, type.Size));
                }
                else
                {
                    foreach (Field field in type.Struct.Fields!)
                    {
                        groups.Add(Of(field.Type), 1);
                    }
                }
                _structs.Add(type.Struct, groups);
                break;
            default:
                groups.Add(new Group(NameOf(type), 1, type.Size));
                break;
        }
        return groups;
    }

    private static string NameOf(CType type)
    {
        return type.Kind switch
        {
            TypeKind.Char => "char",
            TypeKind.Trit => "trit",
            TypeKind.Int => "word",
            TypeKind.Float => "float",
            _ => "pointer",
        };
    }
}
