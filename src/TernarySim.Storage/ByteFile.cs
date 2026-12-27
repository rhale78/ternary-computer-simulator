namespace TernarySim.Storage;

/// <summary>Files of bytes, whatever they hold: one byte per tryte in the machine.</summary>
public static class ByteFile
{
    private static readonly string[] Types = [".BIN", ".DAT", ".BMP", ".PNG", ".WAV", ".ZIP", ".GZ", ".TAR", ".JPG", ".GIF", ".PDF"];

    public static bool IsFor(string name)
    {
        return Types.Contains(Path.GetExtension(name), StringComparer.OrdinalIgnoreCase);
    }
}
