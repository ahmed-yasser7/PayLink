namespace PayLink.Domain.Notifications;

public enum NotificationStatus
{
    Pending,      
    Sent,         
    Undelivered   
}

public enum NotificationChannel
{
    Sms,
    Push,
    Email
}