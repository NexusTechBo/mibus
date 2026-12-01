namespace MiBus.Application.Tracking;

/// <summary>
/// Ventana deslizante de <c>seq</c> ya vistos de una sesión (como la ventana anti-repetición de IPsec):
/// un mapa de bits de <see cref="Size"/> posiciones detrás del mayor <c>seq</c> recibido.
/// Memoria fija (~200 bytes) sin importar cuántas posiciones envíe la sesión.
/// </summary>
/// <remarks>
/// Un <c>seq</c> más viejo que la ventana se considera duplicado. Es seguro porque la cola del chofer
/// guarda como máximo 720 posiciones: nunca reenvía algo más de 720 lugares atrás de lo último que envió.
/// No es seguro para hilos: el llamador sincroniza con <c>lock</c> sobre la instancia.
/// </remarks>
internal sealed class SequenceWindow
{
    /// <summary>Tamaño de la ventana (múltiplo de 64).</summary>
    public const int Size = 1024;

    private readonly ulong[] _bits = new ulong[Size / 64];
    private long _highest;
    private bool _hasAny;
    private long _lastActivityTicks;

    /// <summary>Marca de tiempo (ticks UTC) del último uso; sirve para olvidar sesiones inactivas.</summary>
    public long LastActivityTicks
    {
        get => Volatile.Read(ref _lastActivityTicks);
        set => Volatile.Write(ref _lastActivityTicks, value);
    }

    /// <summary>Registra <paramref name="seq"/> si no se había visto.</summary>
    /// <returns><see langword="true"/> si es nuevo; <see langword="false"/> si es duplicado o más viejo que la ventana.</returns>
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
            // La resta envuelve sin error y el cast a ulong da la diferencia real (cabe en 64 bits sin signo).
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

    // 2^64 es múltiplo de Size, así que el módulo sobre el valor sin signo es consistente también para seq negativos.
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
