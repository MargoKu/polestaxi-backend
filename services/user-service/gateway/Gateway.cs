namespace PolesTaxi.UserService.Gateway;

public interface IDriverGateway
{
    Task RegisterDriver(string userId, CancellationToken cancellationToken);
}

public interface IWalletGateway
{
    Task CreateWallet(string userId, CancellationToken cancellationToken);
}

public sealed class NoopDriverGateway : IDriverGateway
{
    public Task RegisterDriver(string userId, CancellationToken cancellationToken) => Task.CompletedTask;
}

public sealed class NoopWalletGateway : IWalletGateway
{
    public Task CreateWallet(string userId, CancellationToken cancellationToken) => Task.CompletedTask;
}

public interface IGateway
{
}

public sealed class Gateway : IGateway
{
}
