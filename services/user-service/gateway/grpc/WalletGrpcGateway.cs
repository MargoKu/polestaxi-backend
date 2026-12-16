using Grpc.Core;
using PolesTaxi.Contracts.Wallet.V1;
using PolesTaxi.Shared.Errors;

namespace PolesTaxi.UserService.Gateway.Grpc;

public sealed class WalletGrpcGateway : IWalletGateway
{
    private readonly WalletService.WalletServiceClient _client;

    public WalletGrpcGateway(WalletService.WalletServiceClient client)
    {
        _client = client;
    }

    public async Task CreateWallet(string userId, CancellationToken cancellationToken)
    {
        try
        {
            await _client.CreateWalletAsync(new CreateWalletRequest
            {
                UserId = userId,
                Currency = "RUB"
            }, cancellationToken: cancellationToken);
        }
        catch (RpcException ex) when (ex.StatusCode == StatusCode.AlreadyExists)
        {
            throw AppException.Conflict("wallet already exists");
        }
    }
}
