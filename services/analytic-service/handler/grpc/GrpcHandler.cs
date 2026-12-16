using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using PolesTaxi.AnalyticService.Entity.Service;
using PolesTaxi.AnalyticService.Service;
using PolesTaxi.Contracts.Analytic.V1;

namespace PolesTaxi.AnalyticService.Handler.Grpc;

public sealed class AnalyticGrpcHandler : global::PolesTaxi.Contracts.Analytic.V1.AnalyticService.AnalyticServiceBase
{
    private readonly IAnalyticAppService _service;

    public AnalyticGrpcHandler(IAnalyticAppService service)
    {
        _service = service;
    }

    public override async Task<OrderStatsResponse> GetOrderStats(StatsRangeRequest request, ServerCallContext context)
    {
        var (from, to) = Range(request);
        var stats = await _service.GetOrderStats(from, to, context.CancellationToken);
        return ToOrder(stats);
    }

    public override async Task<RatingStatsResponse> GetRatingStats(StatsRangeRequest request, ServerCallContext context)
    {
        var (from, to) = Range(request);
        var stats = await _service.GetRatingStats(from, to, context.CancellationToken);
        return ToRating(stats);
    }

    public override async Task<DashboardResponse> GetDashboard(StatsRangeRequest request, ServerCallContext context)
    {
        var (from, to) = Range(request);
        var (orders, ratings) = await _service.GetDashboard(from, to, context.CancellationToken);
        return new DashboardResponse
        {
            Orders = ToOrder(orders),
            Ratings = ToRating(ratings),
            ActiveUsers = 0,
            AvailableDrivers = 0
        };
    }

    private static (DateTime From, DateTime To) Range(StatsRangeRequest request)
    {
        var to = request.To is null || request.To.Seconds == 0 ? DateTime.UtcNow : request.To.ToDateTime();
        var from = request.From is null || request.From.Seconds == 0 ? to.AddDays(-30) : request.From.ToDateTime();
        return (from.ToUniversalTime(), to.ToUniversalTime());
    }

    private static OrderStatsResponse ToOrder(OrderStats stats) => new()
    {
        TotalOrders = stats.TotalOrders,
        Completed = stats.Completed,
        Cancelled = stats.Cancelled,
        AveragePrice = stats.AveragePrice,
        AverageDistanceMeters = stats.AverageDistanceMeters
    };

    private static RatingStatsResponse ToRating(RatingStats stats) => new()
    {
        AverageDriverRating = stats.AverageDriverRating,
        AverageUserRating = stats.AverageUserRating,
        RatedTrips = stats.RatedTrips
    };
}
