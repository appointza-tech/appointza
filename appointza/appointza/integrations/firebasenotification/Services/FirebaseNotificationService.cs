namespace appointza.FirebaseNotification.Services
{
    /// <summary>
    /// Compatibility facade delegating push notification sends to FirebaseAdminNotificationService (FCM HTTP v1).
    /// Google retired the legacy https://fcm.googleapis.com/fcm/send endpoint in June 2024.
    /// </summary>
    public class FirebaseNotificationService
    {
        private readonly FirebaseAdminNotificationService _firebaseAdminService;
        private readonly ILogger<FirebaseNotificationService> _logger;

        public FirebaseNotificationService(
            FirebaseAdminNotificationService firebaseAdminService,
            ILogger<FirebaseNotificationService> logger)
        {
            _firebaseAdminService = firebaseAdminService;
            _logger = logger;
        }

        public async Task<bool> SendNotificationAsync(string pushToken, string title, string body, Dictionary<string, string>? data = null)
        {
            var (success, error) = await _firebaseAdminService.SendNotificationAsync(pushToken, title, body, data);
            if (!success && !string.IsNullOrWhiteSpace(error))
            {
                _logger.LogWarning("Push notification send failed: {Error}", error);
            }
            return success;
        }

        public async Task<bool> SendAppointmentSuccessNotificationAsync(long userId, string appointmentDetails)
        {
            var (success, error) = await _firebaseAdminService.SendAppointmentSuccessNotificationAsync(userId, appointmentDetails);
            if (!success && !string.IsNullOrWhiteSpace(error))
            {
                _logger.LogWarning("Appointment success push failed for user {UserId}: {Error}", userId, error);
            }
            return success;
        }
    }
}


