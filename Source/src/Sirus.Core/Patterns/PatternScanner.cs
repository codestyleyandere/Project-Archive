namespace Sirus.Core.Patterns;

/// <summary>Pure search over the caller's buffer. Positions are byte indices.</summary>
public static class PatternScanner
{
    public static int Find(ReadOnlySpan<byte> buffer, Signature signature)
    {
        ArgumentNullException.ThrowIfNull(signature);
        for (int start = 0; start <= buffer.Length - signature.Length; ++start)
        {
            int index = 0;
            while (index < signature.Length &&
                   (signature[index] is not byte expected || buffer[start + index] == expected))
                ++index;
            if (index == signature.Length)
                return start;
        }

        return -1;
    }

    public static int FindUnique(ReadOnlySpan<byte> buffer, Signature signature)
    {
        int first = Find(buffer, signature);
        if (first != -1 && Find(buffer[(first + 1)..], signature) != -1)
            throw new InvalidDataException("Сигнатура неоднозначна.");
        return first;
    }
}
