namespace PayLink.IntegrationTests.Payments;

public sealed class SqlServerFactAttribute : FactAttribute
{
    public const string EnvVarName = "PAYLINK_TEST_CONNECTION_STRING";

    public SqlServerFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(EnvVarName)))
        {
            Skip = $"Skipped: set {EnvVarName} to run SQL Server integration tests.";
        }
    }
}

public sealed class SqlServerTheoryAttribute : TheoryAttribute
{
    public SqlServerTheoryAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(SqlServerFactAttribute.EnvVarName)))
        {
            Skip = $"Skipped: set {SqlServerFactAttribute.EnvVarName} to run SQL Server integration tests.";
        }
    }
}
