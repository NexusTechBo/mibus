using MiBus.Application.Tracking;

namespace MiBus.UnitTests.Tracking;

public sealed class SequenceWindowTests
{
    [Fact]
    public void TryRegister_NewAndRepeatedSeq()
    {
        var window = new SequenceWindow();

        Assert.True(window.TryRegister(10));
        Assert.False(window.TryRegister(10));
        Assert.True(window.TryRegister(11));
        Assert.True(window.TryRegister(5));
        Assert.False(window.TryRegister(5));
    }

    [Fact]
    public void TryRegister_SeqOlderThanWindow_IsDuplicate()
    {
        var window = new SequenceWindow();
        window.TryRegister(SequenceWindow.Size + 100);

        Assert.False(window.TryRegister(100));
        Assert.True(window.TryRegister(101));
    }

    [Fact]
    public void TryRegister_AfterAdvance_ReusedSlotsAreCleared()
    {
        var window = new SequenceWindow();
        for (var seq = 0; seq < 10; seq++)
        {
            window.TryRegister(seq);
        }

        // Avanza menos que la ventana (highest 9 → Size + 5): los slots que comparten índice con 0..4 se
        // liberan para los seq nuevos, y 6..9 siguen dentro de la ventana y registrados.
        Assert.True(window.TryRegister(SequenceWindow.Size + 5));
        Assert.True(window.TryRegister(SequenceWindow.Size + 3));
        Assert.False(window.TryRegister(SequenceWindow.Size + 3));
        Assert.False(window.TryRegister(6));
        Assert.False(window.TryRegister(5));

        // Salto mayor que la ventana: todo se limpia.
        Assert.True(window.TryRegister(10 * SequenceWindow.Size));
        Assert.True(window.TryRegister((10 * SequenceWindow.Size) - 1));
    }

    [Fact]
    public void TryRegister_ExtremeValues_DoNotOverflow()
    {
        var window = new SequenceWindow();

        Assert.True(window.TryRegister(long.MinValue));
        Assert.True(window.TryRegister(long.MaxValue));
        Assert.False(window.TryRegister(long.MinValue));
        Assert.True(window.TryRegister(long.MaxValue - 1));
        Assert.False(window.TryRegister(long.MaxValue));
    }
}
