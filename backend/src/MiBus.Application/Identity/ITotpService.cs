namespace MiBus.Application.Identity;

public interface ITotpService
{
    byte[] GenerateSecret();

    string ToBase32(byte[] secret);

    string BuildOtpAuthUri(byte[] secret, string accountName);

    long? FindMatchingStep(byte[] secret, string code, DateTimeOffset at);
}
