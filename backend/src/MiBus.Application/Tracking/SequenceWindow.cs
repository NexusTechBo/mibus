namespace MiBus.Application.Tracking;

internal sealed class SequenceWindow
{
    public const int Size = 1024;

    private readonly ulong[] _bits = new ulong[Size / 64];
    private long _highest;
    private bool _hasAny;
    private long _lastActivityTicks;

    public long LastActivityTicks
    {
        get => Volatile.Read(ref _lastActivityTicks);
        set => Volatile.Write(ref _lastActivityTicks, value);
    }

    public bool TryRegister(long seq)
    {
        if (!_hasAny)
        {
            _hasAny = true;
            _highest = seq;
            SetBit(seq);
            return true;
        }

        if (seq > _highest)
        {
            var advance = unchecked((ulong)(seq - _highest));
            if (advance >= Size)
            {
                Array.Clear(_bits);
            }
            else
            {
                for (var s = _highest + 1; s < seq; s++)
                {
                    ClearBit(s);
                }
            }

            _highest = seq;
            SetBit(seq);
            return true;
        }

        var behind = unchecked((ulong)(_highest - seq));
        if (behind >= Size || IsSet(seq))
        {
            return false;
        }

        SetBit(seq);
        return true;
    }

    private static int Index(long seq) => (int)(unchecked((ulong)seq) % Size);

    private bool IsSet(long seq)
    {
        var index = Index(seq);
        return (_bits[index >> 6] & (1UL << (index & 63))) != 0;
    }

    private void SetBit(long seq)
    {
        var index = Index(seq);
        _bits[index >> 6] |= 1UL << (index & 63);
    }

    private void ClearBit(long seq)
    {
        var index = Index(seq);
        _bits[index >> 6] &= ~(1UL << (index & 63));
    }
}
