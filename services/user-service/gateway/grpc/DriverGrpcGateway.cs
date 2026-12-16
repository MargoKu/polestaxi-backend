using Grpc.Core;
using PolesTaxi.Contracts.Driver.V1;
using PolesTaxi.Shared.Errors;

namespace PolesTaxi.UserService.Gateway.Grpc;

public sealed class DriverGrpcGateway : IDriverGateway
{
    private readonly DriverService.DriverServiceClient _client;

    public DriverGrpcGateway(DriverService.DriverServiceClient client)
    {
        _client = client;
    }

    public async Task RegisterDriver(string userId, CancellationToken cancellationToken)
    {
        try
        {
            await _client.RegisterAsync(new RegisterDriverRequest
            {
                UserId = userId,
                TaxiType = TaxiType.Economy,
                LicensePlate = "PENDING"
            }, cancellationToken: cancellationToken);
        }
        catch (RpcException ex) when (ex.StatusCode == StatusCode.AlreadyExists)
        {
            throw AppException.Conflict("driver already exists");
        }
    }
}
