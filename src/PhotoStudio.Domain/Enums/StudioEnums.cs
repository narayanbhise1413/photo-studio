namespace PhotoStudio.Domain.Enums;

/// <summary>Progress of a booking, shown to the customer step by step.</summary>
public enum WorkStage
{
    Booked = 0,
    Shoot = 1,
    Editing = 2,
    Album = 3,
    Delivered = 4
}

public enum MessageType
{
    BookingConfirmation = 0,
    PaymentReminder = 1,
    ShootReminder = 2,
    ReviewRequest = 3
}

public enum MessageStatus
{
    Pending = 0,
    Sent = 1,
    Failed = 2,
    Cancelled = 3
}