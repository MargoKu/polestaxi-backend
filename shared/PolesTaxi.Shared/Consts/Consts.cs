namespace PolesTaxi.Shared.Consts;

public static class Roles
{
    public const string User = "User";
    public const string Driver = "Driver";
    public const string Analyst = "Analyst";
    public const string Admin = "Admin";

    public static readonly string[] RegistrationAllowed = [User, Driver];
}

public static class TaxiTypes
{
    public const string Economy = "Economy";
    public const string Comfort = "Comfort";
    public const string Business = "Business";
}

public static class KafkaTopics
{
    public const string DefaultBrokers = "127.0.0.1:9092";

    public const string UserRegistered = "user.registered";
    public const string DriverRegistered = "driver.registered";
    public const string OrderStatusChanged = "order.status_changed";
    public const string PaymentCompleted = "payment.completed";
    public const string TripRated = "trip.rated";

    public static readonly string[] All =
    [
        UserRegistered,
        DriverRegistered,
        OrderStatusChanged,
        PaymentCompleted,
        TripRated
    ];

    public static string BrokersFromEnv()
    {
        var value = Environment.GetEnvironmentVariable("KAFKA_BROKERS");
        return string.IsNullOrWhiteSpace(value) ? DefaultBrokers : value;
    }
}
