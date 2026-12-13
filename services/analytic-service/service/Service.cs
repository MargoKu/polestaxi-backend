using PolesTaxi.AnalyticService.Entity.Service;
using PolesTaxi.AnalyticService.Repository;

namespace PolesTaxi.AnalyticService.Service;

public interface IAnalyticAppService
{
    Task<OrderStats> GetOrderStats(DateTime from, DateTime to, CancellationToken cancellationToken);
    Task<RatingStats> GetRatingStats(DateTime from, DateTime to, CancellationToken cancellationToken);
    Task<(OrderStats Orders, RatingStats Ratings)> GetDashboard(DateTime from, DateTime to, CancellationToken cancellationToken);
    Task OnUserRegistered(UserRegisteredFact fact, CancellationToken cancellationToken);
    Task OnOrderCompleted(OrderCompletedFact fact, CancellationToken cancellationToken);
    Task OnTripRated(TripRatedFact fact, CancellationToken cancellationToken);
}

public sealed class AnalyticAppService : IAnalyticAppService
{
    private readonly IAnalyticRepository _repo;

    public AnalyticAppService(IAnalyticRepository repo)
    {
        _repo = repo;
    }

    public Task<OrderStats> GetOrderStats(DateTime from, DateTime to, CancellationToken cancellationToken) =>
        _repo.GetOrderStats(from, to, cancellationToken);

    public Task<RatingStats> GetRatingStats(DateTime from, DateTime to, CancellationToken cancellationToken) =>
        _repo.GetRatingStats(from, to, cancellationToken);

    public async Task<(OrderStats Orders, RatingStats Ratings)> GetDashboard(DateTime from, DateTime to, CancellationToken cancellationToken)
    {
        var orders = await _repo.GetOrderStats(from, to, cancellationToken);
        var ratings = await _repo.GetRatingStats(from, to, cancellationToken);
        return (orders, ratings);
    }

    public Task OnUserRegistered(UserRegisteredFact fact, CancellationToken cancellationToken) =>
        _repo.InsertUserRegistered(fact, cancellationToken);

    public Task OnOrderCompleted(OrderCompletedFact fact, CancellationToken cancellationToken) =>
        _repo.InsertOrderCompleted(fact, cancellationToken);

    public Task OnTripRated(TripRatedFact fact, CancellationToken cancellationToken) =>
        _repo.InsertTripRated(fact, cancellationToken);
}
