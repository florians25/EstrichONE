using EstrichOne.Api.Modules.Identity.Exports;

namespace EstrichOne.Api.Modules.Identity.Passwords;

internal sealed class PasswordHashing(PasswordHasher hasher) : IPasswordHashing
{
    public string Hash(string password) => hasher.Hash(password);

    public bool Verify(string password, string? hash) => hasher.Verify(password, hash);

    public string? Problem(string? password, string userName, string? email) => PasswordPolicy.Validate(password, userName, email);
}
