using Google.Protobuf;
using PolesTaxi.Contracts.Events.V1;
using PolesTaxi.Contracts.User.V1;
using PolesTaxi.Shared.Consts;
using PolesTaxi.Shared.Errors;
using PolesTaxi.Shared.Kafka;
using PolesTaxi.Shared.Types;
using PolesTaxi.Shared.Validation;
using PolesTaxi.UserService.Entity.Service;
using PolesTaxi.UserService.Gateway;
using PolesTaxi.UserService.Repository;
using DomainRole = PolesTaxi.Shared.Types.Role;
using UserEntity = PolesTaxi.UserService.Entity.Service.User;

namespace PolesTaxi.UserService.Service;

public interface IUserAppService
{
    Task<UserEntity> Register(string name, string phone, string email, string password, DomainRole role, CancellationToken cancellationToken);
    Task<(string UserId, IReadOnlyList<DomainRole> Roles)> VerifyCredentials(string login, string password, CancellationToken cancellationToken);
    Task<UserEntity> GetMe(string userId, CancellationToken cancellationToken);
    Task<UserEntity> UpdateMe(string userId, string name, string phone, string email, CancellationToken cancellationToken);
    Task ChangePassword(string userId, string currentPassword, string newPassword, CancellationToken cancellationToken);
    Task DeleteMe(string userId, CancellationToken cancellationToken);
    Task<UserEntity> AssignRole(string actorUserId, IReadOnlyList<DomainRole> actorRoles, string targetUserId, DomainRole role, CancellationToken cancellationToken);
    Task<UserEntity> GetRating(string userId, CancellationToken cancellationToken);
}

public sealed class UserAppService : IUserAppService
{
    private readonly IUserRepository _users;
    private readonly IDriverGateway _drivers;
    private readonly IWalletGateway _wallets;
    private readonly IEventProducer _events;

    public UserAppService(IUserRepository users, IDriverGateway drivers, IWalletGateway wallets, IEventProducer events)
    {
        _users = users;
        _drivers = drivers;
        _wallets = wallets;
        _events = events;
    }

    public async Task<UserEntity> Register(string name, string phone, string email, string password, DomainRole role, CancellationToken cancellationToken)
    {
        Fields.Name(name);
        Fields.PhoneNumber(phone);
        Fields.EmailAddress(email);
        Fields.Password(password);
        if (role is not DomainRole.User and not DomainRole.Driver)
        {
            throw AppException.Validation("register role must be USER or DRIVER");
        }

        var now = DateTime.UtcNow;
        var created = await _users.Create(new UserEntity
        {
            Id = string.Empty,
            Name = name.Trim(),
            Phone = phone.Trim(),
            Email = email.Trim(),
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(password),
            Roles = [role],
            Rating = 0,
            RecentRatings = [],
            CreatedAt = now,
            UpdatedAt = now
        }, cancellationToken);

        try
        {
            await _wallets.CreateWallet(created.Id, cancellationToken);
            if (role == DomainRole.Driver)
            {
                await _drivers.RegisterDriver(created.Id, cancellationToken);
            }
        }
        catch
        {
            try
            {
                await _users.SoftDelete(created.Id, cancellationToken);
            }
            catch (Exception cleanup)
            {
                Console.Error.WriteLine($"register compensation failed: {cleanup.Message}");
            }

            throw;
        }

        var payload = new UserRegisteredEvent
        {
            UserId = created.Id,
            Role = (Contracts.User.V1.Role)(int)role,
            OccurredAt = Google.Protobuf.WellKnownTypes.Timestamp.FromDateTime(DateTime.UtcNow)
        };
        await _events.Publish(KafkaTopics.UserRegistered, created.Id, payload.ToByteArray(), cancellationToken);
        return created;
    }

    public async Task<(string UserId, IReadOnlyList<DomainRole> Roles)> VerifyCredentials(string login, string password, CancellationToken cancellationToken)
    {
        Fields.NotEmpty(login, "login");
        Fields.NotEmpty(password, "password");
        UserEntity user;
        try
        {
            user = login.Contains('@', StringComparison.Ordinal)
                ? await _users.GetByEmail(login.Trim(), cancellationToken)
                : await _users.GetByPhone(login.Trim(), cancellationToken);
        }
        catch (AppException ex) when (ex.Code == ErrorCodes.NotFound)
        {
            throw AppException.Unauthorized("invalid credentials");
        }

        if (!BCrypt.Net.BCrypt.Verify(password, user.PasswordHash))
        {
            throw AppException.Unauthorized("invalid credentials");
        }

        return (user.Id, user.Roles);
    }

    public Task<UserEntity> GetMe(string userId, CancellationToken cancellationToken) =>
        _users.GetById(userId, cancellationToken);

    public Task<UserEntity> UpdateMe(string userId, string name, string phone, string email, CancellationToken cancellationToken)
    {
        Fields.Name(name);
        Fields.PhoneNumber(phone);
        Fields.EmailAddress(email);
        return _users.UpdateProfile(userId, new UserProfilePatch
        {
            Name = name.Trim(),
            Phone = phone.Trim(),
            Email = email.Trim().ToLowerInvariant()
        }, cancellationToken);
    }

    public async Task ChangePassword(string userId, string currentPassword, string newPassword, CancellationToken cancellationToken)
    {
        Fields.NotEmpty(currentPassword, "current_password");
        Fields.Password(newPassword);
        var user = await _users.GetById(userId, cancellationToken);
        if (!BCrypt.Net.BCrypt.Verify(currentPassword, user.PasswordHash))
        {
            throw AppException.Unauthorized("current password is wrong");
        }

        await _users.UpdatePasswordHash(userId, BCrypt.Net.BCrypt.HashPassword(newPassword), cancellationToken);
    }

    public Task DeleteMe(string userId, CancellationToken cancellationToken) =>
        _users.SoftDelete(userId, cancellationToken);

    public Task<UserEntity> AssignRole(string actorUserId, IReadOnlyList<DomainRole> actorRoles, string targetUserId, DomainRole role, CancellationToken cancellationToken)
    {
        _ = actorUserId;
        if (!actorRoles.Contains(DomainRole.Admin))
        {
            throw AppException.Forbidden("admin role required");
        }

        if (role is DomainRole.Unspecified)
        {
            throw AppException.Validation("role is required");
        }

        return _users.AddRole(targetUserId, role, cancellationToken);
    }

    public Task<UserEntity> GetRating(string userId, CancellationToken cancellationToken) =>
        _users.GetById(userId, cancellationToken);
}
