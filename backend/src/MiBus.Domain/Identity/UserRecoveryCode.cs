namespace MiBus.Domain.Identity;

public sealed class UserRecoveryCode
{
    public const int CodeHashLength = 32;

    private UserRecoveryCode()
    {
    }

    public Guid Id { get; private init; } = Guid.CreateVersion7();

    public Guid UserId { get; private set; }

    public byte[] CodeHash { get; private set; } = [];

    public DateTimeOffset? UsedAt { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public static UserRecoveryCode Create(Guid userId, byte[] codeHash) => new()
    {
        UserId = userId == Guid.Empty ? throw new ArgumentException("El usuario no puede estar vacío.", nameof(userId)) : userId,
        CodeHash = codeHash is { Length: CodeHashLength }
            ? codeHash
            : throw new ArgumentException($"El hash del código debe tener {CodeHashLength} bytes.", nameof(codeHash)),
    };
}
