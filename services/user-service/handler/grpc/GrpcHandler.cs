using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using PolesTaxi.Contracts.User.V1;
using PolesTaxi.Shared.Hosting;
using PolesTaxi.UserService.Service;
using DomainRole = PolesTaxi.Shared.Types.Role;
using UserEntity = PolesTaxi.UserService.Entity.Service.User;

namespace PolesTaxi.UserService.Handler.Grpc;

public sealed class UserGrpcHandler : global::PolesTaxi.Contracts.User.V1.UserService.UserServiceBase
{
    private readonly IUserAppService _service;

    public UserGrpcHandler(IUserAppService service)
    {
        _service = service;
    }

    public override async Task<UserResponse> Register(RegisterRequest request, ServerCallContext context)
    {
        var user = await _service.Register(
            request.Name,
            request.Phone,
            request.Email,
            request.Password,
            (DomainRole)(int)request.Role,
            context.CancellationToken);
        return ToResponse(user);
    }

    public override async Task<VerifyCredentialsResponse> VerifyCredentials(VerifyCredentialsRequest request, ServerCallContext context)
    {
        var (userId, roles) = await _service.VerifyCredentials(request.Login, request.Password, context.CancellationToken);
        var response = new VerifyCredentialsResponse { UserId = userId };
        response.Roles.AddRange(roles.Select(r => (Role)(int)r));
        return response;
    }

    public override async Task<UserResponse> GetMe(Empty request, ServerCallContext context)
    {
        var user = await _service.GetMe(CallContext.RequireUserId(context), context.CancellationToken);
        return ToResponse(user);
    }

    public override async Task<UserResponse> UpdateMe(UpdateProfileRequest request, ServerCallContext context)
    {
        var user = await _service.UpdateMe(
            CallContext.RequireUserId(context),
            request.Name,
            request.Phone,
            request.Email,
            context.CancellationToken);
        return ToResponse(user);
    }

    public override async Task<Empty> ChangePassword(ChangePasswordRequest request, ServerCallContext context)
    {
        await _service.ChangePassword(
            CallContext.RequireUserId(context),
            request.CurrentPassword,
            request.NewPassword,
            context.CancellationToken);
        return new Empty();
    }

    public override async Task<Empty> DeleteMe(Empty request, ServerCallContext context)
    {
        await _service.DeleteMe(CallContext.RequireUserId(context), context.CancellationToken);
        return new Empty();
    }

    public override async Task<UserResponse> AssignRole(AssignRoleRequest request, ServerCallContext context)
    {
        var user = await _service.AssignRole(
            CallContext.RequireUserId(context),
            CallContext.Roles(context),
            request.UserId,
            (DomainRole)(int)request.Role,
            context.CancellationToken);
        return ToResponse(user);
    }

    public override async Task<RatingResponse> GetRating(Empty request, ServerCallContext context)
    {
        var user = await _service.GetRating(CallContext.RequireUserId(context), context.CancellationToken);
        var response = new RatingResponse { Rating = user.Rating };
        response.RecentRatings.AddRange(user.RecentRatings);
        return response;
    }

    private static UserResponse ToResponse(UserEntity user)
    {
        var response = new UserResponse
        {
            Id = user.Id,
            Name = user.Name,
            Phone = user.Phone,
            Email = user.Email,
            Rating = user.Rating,
            IsDeleted = user.IsDeleted,
            CreatedAt = Timestamp.FromDateTime(DateTime.SpecifyKind(user.CreatedAt.ToUniversalTime(), DateTimeKind.Utc)),
            UpdatedAt = Timestamp.FromDateTime(DateTime.SpecifyKind(user.UpdatedAt.ToUniversalTime(), DateTimeKind.Utc))
        };
        response.Roles.AddRange(user.Roles.Select(r => (Role)(int)r));
        return response;
    }
}
