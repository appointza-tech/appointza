using System.Data;
using System.Net;
using System.Text;
using System.Text.Json;
using appointza.ApiControllers;
using appointza.Controllers;
using appointza.Hubs;
using appointza.Models;
using appointza.Services;
using appointza.Utils;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;

namespace appointza.Tests;

public class EmailAndWhatsAppMediaTests
{
    private sealed class StubHttpMessageHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _handler;

        public List<(HttpMethod Method, string Url, string Body)> Recorded { get; } = new();

        public StubHttpMessageHandler(
            Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler)
        {
            _handler = handler;
        }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            string body = "";
            if (request.Content != null)
            {
                body = await request.Content.ReadAsStringAsync(cancellationToken);
            }
            Recorded.Add((request.Method, request.RequestUri?.ToString() ?? "", body));
            return await _handler(request, cancellationToken);
        }
    }

    private static SecretProtector CreateTestProtector()
    {
        Environment.SetEnvironmentVariable("ASPNETCORE_ENVIRONMENT", "Development");
        return new SecretProtector(Options.Create(new ApplicationEnvironment
        {
            jwtsecret = "unit-test-jwt-secret-material-32b"
        }));
    }

    private static WhatsAppCrmService CreateWhatsAppService(
        FakeDb db,
        long organisationId,
        HttpMessageHandler handler,
        SecretProtector protector)
    {
        var dbProvider = TestContextFactory.CreateDbProvider(db).Object;
        var (state, _) = TestContextFactory.CreateRequestState(new UsersContext
        {
            userid = 10,
            organisationid = organisationId,
        });
        var env = Options.Create(new ApplicationEnvironment
        {
            jwtsecret = "unit-test-jwt-secret-material-32b",
            whatsapp = new ApplicationEnvironmentWhatsAppConfigData { outbound_enabled = true }
        });
        var httpClient = new HttpClient(handler);
        var cloudApi = new WhatsAppCloudApiClient(httpClient, env, NullLogger<WhatsAppCloudApiClient>.Instance);

        var clientProxy = new Mock<IClientProxy>();
        var clients = new Mock<IHubClients>();
        clients.Setup(c => c.Group(It.IsAny<string>())).Returns(clientProxy.Object);
        var hub = new Mock<IHubContext<WhatsAppCrmHub>>();
        hub.SetupGet(h => h.Clients).Returns(clients.Object);
        var realtime = new WhatsAppCrmRealtimePublisher(hub.Object, NullLogger<WhatsAppCrmRealtimePublisher>.Instance);

        var guard = new WhatsAppOutboundGuard(dbProvider, env, NullLogger<WhatsAppOutboundGuard>.Instance);
        var enquirySvc = new EnquiryService(dbProvider, new Mock<IQueryBuilderProvider>().Object, state, new TenantAccessService(dbProvider, state));
        var bookingCrmLink = new BookingCrmEnquiryLinkService(
            enquirySvc,
            dbProvider,
            NullLogger<BookingCrmEnquiryLinkService>.Instance);
        var config = new ConfigurationBuilder().Build();
        var services = new ServiceCollection().BuildServiceProvider();

        return new WhatsAppCrmService(
            dbProvider,
            state,
            protector,
            cloudApi,
            realtime,
            env,
            config,
            guard,
            NullLogger<WhatsAppCrmService>.Instance,
            services,
            enquirySvc,
            bookingCrmLink);
    }

    private static DataTable SingleMessageRow(
        long id,
        long orgId,
        long connId,
        long convId,
        string type = "image",
        string mediaId = "meta-media-1",
        string text = "Look at this")
    {
        var t = new DataTable();
        t.Columns.Add("id", typeof(long));
        t.Columns.Add("organisation_id", typeof(long));
        t.Columns.Add("whatsapp_connection_id", typeof(long));
        t.Columns.Add("conversation_id", typeof(long));
        t.Columns.Add("provider_message_id", typeof(string));
        t.Columns.Add("direction", typeof(string));
        t.Columns.Add("message_type", typeof(string));
        t.Columns.Add("text_content", typeof(string));
        t.Columns.Add("media_id", typeof(string));
        t.Columns.Add("status", typeof(string));
        t.Columns.Add("failure_reason", typeof(string));
        t.Columns.Add("provider_timestamp", typeof(DateTime));
        t.Columns.Add("created_at", typeof(DateTime));
        t.Columns.Add("updated_at", typeof(DateTime));
        var now = DateTime.UtcNow;
        t.Rows.Add(id, orgId, connId, convId, "wamid.1", "inbound", type, text, mediaId, "received", "", now, now, now);
        return t;
    }

    [Fact]
    public async Task EmailMailService_GetConnectionStatus_ReturnsConnectedAppInfoWithoutExposingSecret()
    {
        var db = new FakeDb();
        var (state, _) = TestContextFactory.CreateRequestState(new UsersContext
        {
            userid = 5,
            organisationid = 16,
        });
        var protector = CreateTestProtector();
        var mail = new OrganisationEmailMailService(
            TestContextFactory.CreateDbProvider(db).Object,
            state,
            protector,
            NullLogger<OrganisationEmailMailService>.Instance);

        // No row -> connected = false
        db.EnqueueQueryResult(new DataTable());
        var empty = await mail.GetConnectionStatusAsync();
        Assert.False(empty.connected);

        // Connected row with App name "Appointza" + encrypted password
        var table = new DataTable();
        table.Columns.Add("integration_id", typeof(long));
        table.Columns.Add("connection_name", typeof(string));
        table.Columns.Add("status", typeof(string));
        table.Columns.Add("email_provider", typeof(string));
        table.Columns.Add("email_address", typeof(string));
        table.Columns.Add("sender_name", typeof(string));
        table.Columns.Add("reply_to", typeof(string));
        table.Columns.Add("smtp_host", typeof(string));
        table.Columns.Add("smtp_port", typeof(int));
        table.Columns.Add("has_smtp_password", typeof(bool));
        table.Rows.Add(9L, "Appointza", "connected", "gmail", "clinic@example.com", "Clinic", "clinic@example.com", "smtp.gmail.com", 587, true);
        db.EnqueueQueryResult(table);

        var status = await mail.GetConnectionStatusAsync();
        Assert.True(status.connected);
        Assert.Equal("Appointza", status.connection_name);
        Assert.Equal("clinic@example.com", status.email_address);
        Assert.True(status.has_smtp_password);
    }

    [Fact]
    public async Task EmailMailService_ReplyAsync_RejectsEmptyBodyOrCrossOrgMessage()
    {
        var db = new FakeDb();
        var (state, _) = TestContextFactory.CreateRequestState(new UsersContext
        {
            userid = 5,
            organisationid = 16,
        });
        var protector = CreateTestProtector();
        var mail = new OrganisationEmailMailService(
            TestContextFactory.CreateDbProvider(db).Object,
            state,
            protector,
            NullLogger<OrganisationEmailMailService>.Instance);

        var credTable = new DataTable();
        credTable.Columns.Add("integration_id", typeof(long));
        credTable.Columns.Add("connection_name", typeof(string));
        credTable.Columns.Add("email_provider", typeof(string));
        credTable.Columns.Add("email_address", typeof(string));
        credTable.Columns.Add("sender_name", typeof(string));
        credTable.Columns.Add("reply_to", typeof(string));
        credTable.Columns.Add("smtp_host", typeof(string));
        credTable.Columns.Add("smtp_port", typeof(int));
        credTable.Columns.Add("smtp_tls_mode", typeof(string));
        credTable.Columns.Add("smtp_username", typeof(string));
        credTable.Rows.Add(9L, "Appointza", "gmail", "clinic@example.com", "Clinic", "clinic@example.com", "smtp.gmail.com", 587, "starttls", "clinic@example.com");

        var secretTable = new DataTable();
        secretTable.Columns.Add("encrypted_value", typeof(string));
        secretTable.Rows.Add(protector.Encrypt("appcode16chars00"));

        db.EnqueueQueryResult(credTable.Copy());
        db.EnqueueQueryResult(secretTable.Copy());
        await Assert.ThrowsAsync<Exception>(() =>
            mail.ReplyAsync(new EmailReplyReq { message_id = 1, body_text = "   " }));

        db.EnqueueQueryResult(credTable);
        db.EnqueueQueryResult(secretTable);
        // Empty lookup result simulates message belonging to another org / missing
        db.EnqueueQueryResult(new DataTable());
        var ex = await Assert.ThrowsAsync<Exception>(() =>
            mail.ReplyAsync(new EmailReplyReq { message_id = 999, body_text = "Thanks for writing!" }));
        Assert.Contains("not found", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task WhatsAppCloudApiClient_UploadSendAndDownloadMedia_WorkWithGraphApi()
    {
        var imageBytes = new byte[] { 0x89, 0x50, 0x4E, 0x47 };
        var handler = new StubHttpMessageHandler((req, _) =>
        {
            var url = req.RequestUri!.ToString();
            if (url.EndsWith("/12345/media"))
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("{\"id\":\"meta-media-777\"}", Encoding.UTF8, "application/json")
                });
            }
            if (url.EndsWith("/12345/messages"))
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("{\"messages\":[{\"id\":\"wamid.img.1\"}]}", Encoding.UTF8, "application/json")
                });
            }
            if (url.EndsWith("/meta-media-777"))
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(
                        "{\"url\":\"https://lookaside.fbsbx.com/wa-media/blob\",\"mime_type\":\"image/png\"}",
                        Encoding.UTF8,
                        "application/json")
                });
            }
            if (url.StartsWith("https://lookaside.fbsbx.com/"))
            {
                var msg = new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new ByteArrayContent(imageBytes)
                };
                msg.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("image/png");
                return Task.FromResult(msg);
            }
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        });

        var client = new WhatsAppCloudApiClient(
            new HttpClient(handler),
            Options.Create(new ApplicationEnvironment()),
            NullLogger<WhatsAppCloudApiClient>.Instance);

        var upload = await client.UploadMediaAsync("12345", "token-abc", imageBytes, "pic.png", "image/png");
        Assert.True(upload.success);
        Assert.Equal("meta-media-777", upload.media_id);

        var send = await client.SendImageAsync("12345", "token-abc", "9876543210", upload.media_id, "Receipt");
        Assert.True(send.success);
        Assert.Equal("wamid.img.1", send.provider_message_id);
        var sentJson = handler.Recorded.Single(r => r.Url.EndsWith("/12345/messages")).Body;
        using (var doc = JsonDocument.Parse(sentJson))
        {
            Assert.Equal("image", doc.RootElement.GetProperty("type").GetString());
            Assert.Equal("meta-media-777", doc.RootElement.GetProperty("image").GetProperty("id").GetString());
            Assert.Equal("Receipt", doc.RootElement.GetProperty("image").GetProperty("caption").GetString());
        }

        var dl = await client.DownloadMediaAsync("meta-media-777", "token-abc");
        Assert.True(dl.success);
        Assert.Equal("image/png", dl.content_type);
        Assert.Equal(imageBytes, dl.bytes);
    }

    [Fact]
    public async Task WhatsAppCrmService_GetMessageMedia_ServesStoredBytesOrCachesFromMeta()
    {
        var db = new FakeDb();
        var protector = CreateTestProtector();
        var downloadedBytes = new byte[] { 1, 2, 3, 4 };
        var handler = new StubHttpMessageHandler((req, _) =>
        {
            var url = req.RequestUri!.ToString();
            if (url.EndsWith("/meta-media-lazy"))
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(
                        "{\"url\":\"https://lookaside.fbsbx.com/lazy\",\"mime_type\":\"image/jpeg\"}",
                        Encoding.UTF8,
                        "application/json")
                });
            }
            if (url == "https://lookaside.fbsbx.com/lazy")
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new ByteArrayContent(downloadedBytes)
                });
            }
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        });

        var service = CreateWhatsAppService(db, 16, handler, protector);

        // 1. Cached bytes returned immediately without calling Meta
        db.EnqueueQueryResult(SingleMessageRow(11, 16, 3, 5, "image", "meta-cached"));
        var mediaTable = new DataTable();
        mediaTable.Columns.Add("content", typeof(byte[]));
        mediaTable.Columns.Add("content_type", typeof(string));
        mediaTable.Columns.Add("file_name", typeof(string));
        mediaTable.Rows.Add(new byte[] { 9, 8, 7 }, "image/webp", "stored.webp");
        db.EnqueueQueryResult(mediaTable);

        var cached = await service.GetMessageMedia(11);
        Assert.NotNull(cached);
        Assert.Equal("image/webp", cached!.content_type);
        Assert.Equal(new byte[] { 9, 8, 7 }, cached.bytes);
        Assert.Empty(handler.Recorded);

        // 2. Missing from cache -> downloads from Meta & persists into whatsapp_media
        db.EnqueueQueryResult(SingleMessageRow(12, 16, 3, 5, "image", "meta-media-lazy"));
        db.EnqueueQueryResult(new DataTable()); // no cached whatsapp_media row
        var connTable = new DataTable();
        connTable.Columns.Add("organisation_id", typeof(long));
        connTable.Columns.Add("integration_id", typeof(long));
        connTable.Columns.Add("whatsapp_connection_id", typeof(long));
        connTable.Columns.Add("phone_number_id", typeof(string));
        connTable.Columns.Add("waba_id", typeof(string));
        connTable.Columns.Add("business_phone", typeof(string));
        connTable.Columns.Add("status", typeof(string));
        connTable.Columns.Add("is_active", typeof(bool));
        connTable.Columns.Add("encrypted_value", typeof(string));
        connTable.Rows.Add(16L, 2L, 3L, "998877", "waba1", "919999999999", "connected", true, protector.Encrypt("secret-tok"));
        db.EnqueueQueryResult(connTable);

        var fetched = await service.GetMessageMedia(12);
        Assert.NotNull(fetched);
        Assert.Equal(downloadedBytes, fetched!.bytes);
        Assert.Contains(db.ExecutedCommands, c => c.CommandText.Contains("INSERT INTO whatsapp_media", StringComparison.OrdinalIgnoreCase));

        // 3. Rejects invalid MIME types before hitting DB/Meta
        await Assert.ThrowsAsync<Exception>(() =>
            service.SendImage(5, new byte[] { 1, 2, 3 }, "doc.pdf", "application/pdf"));
    }

    [Fact]
    public async Task WhatsAppCrmController_SendImageMessage_ValidatesFileAndSize()
    {
        var db = new FakeDb();
        var protector = CreateTestProtector();
        var handler = new StubHttpMessageHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)));
        var service = CreateWhatsAppService(db, 16, handler, protector);
        var controller = new WhatsAppCrmController(service);

        var emptyResult = await controller.SendImageMessage(5, null, null);
        Assert.IsType<BadRequestObjectResult>(emptyResult.Result);

        var bigBytes = new byte[WhatsAppCrmService.MaxWhatsAppImageBytes + 1];
        var bigStream = new MemoryStream(bigBytes);
        var oversizeFile = new FormFile(bigStream, 0, bigBytes.Length, "file", "huge.png")
        {
            Headers = new HeaderDictionary(),
            ContentType = "image/png"
        };
        var bigResult = await controller.SendImageMessage(5, oversizeFile, null);
        Assert.IsType<BadRequestObjectResult>(bigResult.Result);
    }
}
