namespace MiBus.Application.Identity;

public interface ITotpSecretProtector
{
    string Protect(byte[] secret, Guid userId);

    byte[] Unprotect(string protectedSecret, Guid userId);
}
