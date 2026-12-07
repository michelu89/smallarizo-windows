using System.Text;

namespace Smallarizo.Core;

public static class StringKey
{
    public static string For(string english)
    {
        var hash = 14695981039346656037UL;
        foreach (var b in Encoding.UTF8.GetBytes(english))
        {
            hash ^= b;
            hash *= 1099511628211UL;
        }
        return "s" + hash.ToString("x16");
    }

    public const string OneSuffix = "_one";
}
