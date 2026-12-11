using appointza.AwsS3;
using appointza.Services;
using appointza.Authentication.Services;
using appointza.FirebaseNotification.Services;
using appointza.Sms.Services;
using appointza.WhatsAppMsg.Services;
using appointza.Utils;
using appointza.AI.Abstractions;
using appointza.AI.Context;
using appointza.AI.Knowledge;
using appointza.AI.Orchestration;
using appointza.AI.Providers;
using appointza.AI.Tools;
using CampuszaServices = appointza.Services.Campusza;
using Microsoft.Extensions.Options;

namespace appointza
{
    public static class ServicesConfiguration
    {
        public static void AddCustomServices(this IServiceCollection services)
        {
            services.AddSingleton<UserSocketService>();
            services.AddSingleton<IQueryBuilderProvider, QueryBuilderProvider>();
            services.AddTransient<CustomCryptography>();

            // AWS S3
            services.AddSingleton<AwsS3Service>();

            // HTTP Client for Razorpay
            services.AddHttpClient<Razorpay.RazorpayService>(client =>
            {
                client.Timeout = TimeSpan.FromSeconds(30);
                client.DefaultRequestHeaders.Add("User-Agent", "appointza/1.0");
            });
            services.AddScoped<Razorpay.RazorpayService>();
            
            // HTTP Client for Firebase Notifications
            services.AddHttpClient<FirebaseNotificationService>(client =>
            {
                client.Timeout = TimeSpan.FromSeconds(30);
                client.DefaultRequestHeaders.Add("User-Agent", "appointza/1.0");
            });
            services.AddScoped<FirebaseNotificationService>();
            
            // Firebase Admin SDK for Notifications
            services.AddScoped<FirebaseAdminNotificationService>();

            // HTTP Client for WhatsApp API
            services.AddHttpClient<WhatsAppMsg.Services.WhatsAppService>(client =>
            {
                client.Timeout = TimeSpan.FromSeconds(30);
                client.DefaultRequestHeaders.Add("User-Agent", "appointza/1.0");
            });
            services.AddScoped<WhatsAppMsg.Services.WhatsAppService>();

            // HTTP Client for Google Geocoding API
            services.AddHttpClient<GoogleGeocodingService>(client =>
            {
                client.Timeout = TimeSpan.FromSeconds(30);
                client.DefaultRequestHeaders.Add("User-Agent", "appointza/1.0");
            });
            services.AddScoped<GoogleGeocodingService>();

            // SMS Service
            services.AddScoped<Sms.Services.SmsService>();

            //DB - Optimized service lifetimes
            services.AddScoped<FilesService>(); // Changed from Transient to Scoped
          
            services.AddScoped<OrganisationLocationService>(); // Changed from Transient to Scoped
            services.AddScoped<appointza.Services.OrganisationService>(); // Changed from Transient to Scoped
            services.AddScoped<Authentication.Services.UserSessionService>(); // Changed from Transient to Scoped - moved to Authentication
            services.AddScoped<Authentication.Services.UsersService>(); // Changed from Transient to Scoped - moved to Authentication
            services.AddScoped<Authentication.Services.AuthService>(); // Authentication service
            services.AddScoped<CampuszaAuthService>();
            services.AddScoped<PlatformUserCredentialService>();
            services.AddScoped<UserProductProfileService>();
            services.AddScoped<ReferenceTypeService>(); // Changed from Transient to Scoped
            services.AddScoped<ReferenceValueService>();
            services.AddScoped<OrganisationServicesService>();
            services.AddScoped<OrganisationServiceTimingService>();
            services.AddScoped<AppoinmentService>();
            services.AddScoped<StaffService>();
            services.AddScoped<TimelineService>();
            services.AddScoped<PaymentService>();
            services.AddScoped<LeaveDatesService>();
            services.AddScoped<OrganisationSiteService>();
            services.AddScoped<QRCoderService>();
            services.AddScoped<AdminService>();
            services.AddScoped<SuperAdminService>();
            services.AddScoped<NapzService>();
            services.AddScoped<NapzCloudService>();
            services.AddScoped<NapzGoogleProxyService>();
            services.AddScoped<AppointmentRecordService>();
            services.AddScoped<EventService>();
            services.AddScoped<EventBookingService>();
            services.AddScoped<ReviewService>();
            services.AddScoped<PaymentGatewayCredentialsService>();
            services.AddScoped<SecretProtector>();
            services.AddScoped<OrganisationCommunicationIntegrationService>();
            services.AddScoped<OrganisationEmailMailService>();
            services.AddScoped<EmailCampaignService>();
            services.AddScoped<BookingEmailDispatcher>();
            services.AddSingleton<IBookingEmailSender, BookingEmailSender>();
            services.AddScoped<ReportDefinitionService>();
            services.AddScoped<ReportCatalogSeedService>();
            services.AddScoped<ReportDemoDataSeedService>();
            services.AddScoped<ReportParameterOptionsService>();
            services.AddScoped<ReportExecutionService>();
            services.AddScoped<ReportExportService>();
            // BUG-67: bound Meta Graph calls so template sync / send cannot hang forever.
            services.AddHttpClient<WhatsAppCloudApiClient>(client =>
            {
                client.Timeout = TimeSpan.FromSeconds(30);
            });
            services.AddSingleton<WhatsAppCrmRealtimePublisher>();
            services.AddScoped<WhatsAppOutboundGuard>();
            services.AddScoped<WhatsAppCrmService>();
            services.AddScoped<WhatsAppTemplateService>();
            services.AddScoped<WhatsAppCampaignService>();
            services.AddScoped<WhatsAppCampaignDispatchService>();
            services.AddScoped<WhatsAppAutomationService>();
            services.AddSingleton<WhatsAppAutomationPublisher>();
            services.AddHostedService<WhatsAppWebhookWorker>();
            services.AddHostedService<WhatsAppCampaignWorker>();
            services.AddHostedService<WhatsAppAutomationWorker>();
            services.AddSignalR();
            services.AddScoped<OrganisationCrmCatalogueService>();
            services.AddScoped<CrmLeadDiscoveryService>();
            services.AddScoped<OrganisationSalesProfileService>();
            services.AddScoped<ApplicationSettingsService>();
            services.AddScoped<WebsiteService>();
            services.AddScoped<EnquiryService>();
            services.AddScoped<BookingCrmEnquiryLinkService>();
            services.AddScoped<IntegrationTokenService>();
            services.AddScoped<SubscriptionPlanService>();
            services.AddScoped<CreditWalletService>();
            services.AddScoped<CreditWalletRechargeService>();
            services.AddScoped<OrganisationSubscriptionService>();
            services.AddScoped<OrganisationReferralService>();
            services.AddScoped<OrganisationOnboardingService>();
            services.AddScoped<OrganisationBillingStatsService>();
            services.AddScoped<OrganisationHospitalityContentService>();
            services.AddScoped<OrganisationRoomService>();
            services.AddScoped<GuestHospitalityBookingService>();
            services.AddScoped<OrganisationLoyaltyService>();
            services.AddScoped<BookingFeeService>();
            services.AddScoped<SubscriptionTopUpService>();
            services.AddScoped<SupportTicketService>();
            //        services.AddScoped<OrganisationServiceTimingService>();

            // Appointza AI Assistant
            services.AddOptions<ApplicationEnvironmentAI>()
                .Configure<IOptions<ApplicationEnvironment>>((ai, env) =>
                {
                    var src = env.Value?.AI;
                    if (src == null) return;
                    ai.Provider = src.Provider;
                    ai.Model = src.Model;
                    ai.ApiKey = src.ApiKey;
                    ai.BaseUrl = src.BaseUrl;
                    ai.Enabled = src.Enabled;
                    ai.AssistantName = src.AssistantName;
                });
            services.AddHttpClient("OpenAIAssistant", client =>
            {
                client.Timeout = TimeSpan.FromSeconds(60);
                client.DefaultRequestHeaders.Add("User-Agent", "appointza-assistant/1.0");
            });
            services.AddScoped<IAIProvider>(sp =>
            {
                var http = sp.GetRequiredService<IHttpClientFactory>().CreateClient("OpenAIAssistant");
                var opts = sp.GetRequiredService<IOptions<ApplicationEnvironmentAI>>();
                return new OpenAIProvider(http, opts.Value.ToSettings());
            });
            services.AddScoped<IKnowledgeService, KnowledgeService>();
            services.AddScoped<IAssistantTool, NavigateScreenTool>();
            services.AddScoped<IAssistantTool, ListAvailableRoomsTool>();
            services.AddScoped<IAssistantTool, CreateRoomTool>();
            services.AddScoped<IAssistantTool, CreateServiceTool>();
            services.AddScoped<IAssistantTool, CreateEventTool>();
            services.AddScoped<IToolDispatcher, ToolDispatcher>();
            services.AddScoped<ConversationContextService>();
            services.AddScoped<AssistantOrchestrator>();

            // Campusza product services
            services.AddScoped<CampuszaServices.UserLoginService>();
            services.AddScoped<CampuszaServices.UserService>();
            services.AddScoped<CampuszaServices.EmailService>();
            services.AddScoped<CampuszaServices.OrganizationService>();
            services.AddScoped<CampuszaServices.OrganizationRegistrationService>();
            services.AddScoped<CampuszaServices.AssessmentService>();
            services.AddScoped<CampuszaServices.AttendanceService>();
            services.AddScoped<CampuszaServices.CertificateService>();
            services.AddScoped<CampuszaServices.ClassConfigurationService>();
            services.AddScoped<CampuszaServices.ClassService>();
            services.AddScoped<CampuszaServices.DashboardService>();
            services.AddScoped<CampuszaServices.DocumentRequirementStudentService>();
            services.AddScoped<CampuszaServices.FeeService>();
            services.AddScoped<CampuszaServices.GradeService>();
            services.AddScoped<CampuszaServices.ReferenceValueService>();
            services.AddScoped<CampuszaServices.ReportService>();
            services.AddScoped<CampuszaServices.SettingsService>();
            services.AddScoped<CampuszaServices.StaffService>();
            services.AddScoped<CampuszaServices.StaffLeaveService>();
            services.AddScoped<CampuszaServices.StaffReplacementService>();
            services.AddScoped<CampuszaServices.StaffScheduleService>();
            services.AddScoped<CampuszaServices.StudentGradeService>();
            services.AddScoped<CampuszaServices.StudentPromotionService>();
            services.AddScoped<CampuszaServices.StudentService>();
            services.AddScoped<CampuszaServices.StudentTermService>();
            services.AddScoped<CampuszaServices.SubjectService>();
            services.AddScoped<CampuszaServices.TermService>();

        }
    }
}
