using System;

// H2/H1 - Tiny deterministic RNG for reproducible scenarios. Serialized as a
// plain uint so the stream position survives save/load. Xorshift32 is enough
// for scenario variation (prices, spawn timing); it is not used for combat or
// anything security-sensitive.
[Serializable]
public class GameRng
{
    public uint state;

    public GameRng() : this(1u) { }

    public GameRng(uint seed)
    {
        Reset(seed);
    }

    public void Reset(uint seed)
    {
        state = seed == 0u ? 0x9E3779B9u : seed;
    }

    public uint NextUInt()
    {
        uint x = state;
        x ^= x << 13;
        x ^= x >> 17;
        x ^= x << 5;
        state = x;
        return x;
    }

    public int Range(int minInclusive, int maxInclusive)
    {
        if (maxInclusive < minInclusive)
        {
            int swap = minInclusive;
            minInclusive = maxInclusive;
            maxInclusive = swap;
        }

        int span = maxInclusive - minInclusive + 1;
        return minInclusive + (int)(NextUInt() % (uint)span);
    }

    public float NextFloat01()
    {
        return NextUInt() / (float)uint.MaxValue;
    }
}
