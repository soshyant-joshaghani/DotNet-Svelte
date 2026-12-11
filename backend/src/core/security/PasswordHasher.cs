using BCryptNet = BCrypt.Net.BCrypt;

namespace DotnetSvelte.Core.Security;

public static class PasswordHasher
{
    /// <summary>
    /// The work factor every stored hash is written with. Each step doubles the work, which is the point of it.
    /// </summary>
    public const int ProductionCost = 12;

    private static int _cost = ProductionCost;

    /// <summary>The work factor in use. <see cref="ProductionCost"/> in any deployed app; see <see cref="UseTestCost"/>.</summary>
    public static int Cost => _cost;

    /// <summary>
    /// Lowers the work factor, for the test suite only. BCrypt's deliberate slowness would otherwise be most of a test
    /// run, and a suite that slow stops being run.
    ///
    /// <para>
    /// It is <c>internal</c> and not configuration on purpose: an environment variable or a setting would be a path to
    /// a weak hash on a real host. It is reachable only from the test assembly named in <c>InternalsVisibleTo</c>, so a
    /// deployed app has no way to reach it at all.
    /// </para>
    /// <para>
    /// It cannot invalidate a password: BCrypt stores the cost inside each hash, so <see cref="Verify"/> reads whatever
    /// the stored hash was written with.
    /// </para>
    /// </summary>
    internal static void UseTestCost(int cost) => _cost = Math.Clamp(cost, 4, ProductionCost);

    public static string Hash(string password) =>
        BCryptNet.HashPassword(password, BCryptNet.GenerateSalt(_cost, 'b'));

    // Hashed at the production cost whatever UseTestCost says, so an unknown address costs what a real one does.
    private static readonly Lazy<string> DummyHash =
        new(() => BCryptNet.HashPassword("not-a-real-password", BCryptNet.GenerateSalt(ProductionCost, 'b')));

    /// <summary>
    /// Spends the time of one password check on nothing. The login calls it for an address that has no account, so the
    /// answer takes as long either way and the timing does not tell an attacker which addresses are registered.
    /// </summary>
    public static void VerifyDummy(string password) => BCryptNet.Verify(password, DummyHash.Value);

    /// <summary>Builds the dummy hash now, so the first unknown address is not the one that is slower.</summary>
    public static void WarmUp() => _ = DummyHash.Value;

    /// <summary>False for a wrong password, and for a missing or unreadable hash.</summary>
    public static bool Verify(string password, string? hash)
    {
        if (string.IsNullOrEmpty(hash)) return false;
        try
        {
            return BCryptNet.Verify(password, hash);
        }
        catch (Exception)
        {
            return false;
        }
    }
}
