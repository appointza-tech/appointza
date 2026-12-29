using System.Data;
using appointza.AI.Abstractions;
using appointza.AI.Context;
using appointza.AI.Knowledge;
using appointza.AI.Models;
using appointza.AI.Navigation;
using appointza.AI.Orchestration;
using appointza.AI.Providers;
using Microsoft.Extensions.Options;
using Moq;

namespace appointza.Tests;

public class AssistantHelpTests
{
    [Theory]
    [InlineData("How do I add a new service? Just explain, do not change anything.")]
    [InlineData("How to create a room?")]
    [InlineData("Just explain how to add an event, don't create anything")]
    public void OperationalIntentResolver_DoesNotProposeMutationsForHelpQuestions(string message)
    {
        Assert.Null(OperationalIntentResolver.TryResolve(message));
    }

    [Fact]
    public void NavigationRegistry_NavigatesOnExplicitCommands_ButLeavesSupportQuestionsForHelp()
    {
        var openBookings = NavigationRegistry.MatchFromMessage("open bookings");
        Assert.NotNull(openBookings);
        Assert.Equal("bookings", openBookings!.ScreenId);

        var openTemplates = NavigationRegistry.MatchFromMessage("go to templates");
        Assert.NotNull(openTemplates);
        Assert.Equal("templates", openTemplates!.ScreenId);

        // Help/troubleshooting questions must not be auto-navigated away.
        Assert.Null(NavigationRegistry.MatchFromMessage("How do I connect WhatsApp in CRM?"));
        Assert.Null(NavigationRegistry.MatchFromMessage("My booking calendar save is not working"));
        Assert.Null(NavigationRegistry.MatchFromMessage("Staff invite failed with an error"));
    }

    [Theory]
    [InlineData("How do I reschedule an appointment?", "Bookings / Appointments", true, false)]
    [InlineData("How to check room occupancy and housekeeping?", "Rooms / Hospitality", true, false)]
    [InlineData("How do I set weekday pricing for a service?", "Services / Catalogue", true, false)]
    [InlineData("How do I connect WhatsApp inbox?", "CRM / WhatsApp", true, false)]
    [InlineData("How to publish my booking website template?", "Templates / Website", true, false)]
    [InlineData("How do I invite staff and set permissions?", "Staff", true, false)]
    [InlineData("Razorpay payment webhook is failing", "Payments / Billing", true, false)]
    [InlineData("How to set holiday blackout dates and business hours?", "Profile / Settings", true, false)]
    [InlineData("How do I export sales report to CSV?", "Reports", true, false)]
    [InlineData("That didn't help, still not working", "CRM / WhatsApp", true, true)]
    public void AppointzaHelpGuide_CoversAllModulesAndDetectsEscalation(
        string message,
        string expectedModule,
        bool expectedHelpQuery,
        bool expectedEscalation)
    {
        var match = AppointzaHelpGuide.FindHelp(message, currentScreenId: "crm");

        Assert.NotNull(match.Topic);
        Assert.Equal(expectedModule, match.Topic!.ModuleName);
        Assert.Equal(expectedHelpQuery, match.IsHelpOrIssueQuery);
        Assert.Equal(expectedEscalation, match.IsEscalation);
    }

    [Fact]
    public async Task AssistantOrchestrator_OfflineHelp_ReturnsModuleGuidanceWithNavigateAndTicketFallback()
    {
        var db = new FakeDb();
        // GetHistoryAsync returns empty table
        var historyTable = new DataTable();
        historyTable.Columns.Add("id", typeof(long));
        historyTable.Columns.Add("role", typeof(string));
        historyTable.Columns.Add("content", typeof(string));
        historyTable.Columns.Add("created_at", typeof(DateTime));
        db.EnqueueQueryResult(historyTable);

        var ai = new Mock<IAIProvider>();
        ai.SetupGet(x => x.IsConfigured).Returns(false);

        var knowledge = new Mock<IKnowledgeService>();
        knowledge.Setup(x => x.SearchAsync(It.IsAny<string>(), It.IsAny<long>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync("");

        var tools = new Mock<IToolDispatcher>();
        tools.Setup(x => x.GetTools()).Returns(Array.Empty<IAssistantTool>());

        var orchestrator = new AssistantOrchestrator(
            ai.Object,
            knowledge.Object,
            tools.Object,
            new ConversationContextService(TestContextFactory.CreateDbProvider(db).Object),
            Options.Create(new ApplicationEnvironmentAI()));

        var response = await orchestrator.ChatAsync(
            new AssistantChatRequest
            {
                message = "How do I connect WhatsApp inbox?",
                context = new AssistantClientContext { screenId = "dashboard", language = "en" }
            },
            new AssistantUserContext { OrganisationId = 26, UserId = 5, ScreenId = "dashboard" });

        Assert.Equal("GUIDE", response.intent);
        Assert.Contains("CRM / WhatsApp", response.message);
        Assert.Contains(response.actions, a => a.type == "NAVIGATE" && a.screenId == "crm");
        Assert.Contains(response.actions, a => a.type == "RAISE_TICKET" && a.actionId == "CRM / WhatsApp");
        Assert.Contains("Raise a support ticket", response.suggestions);
    }

    [Fact]
    public async Task AssistantOrchestrator_OfflineEscalation_OffersTicketCreationDirectly()
    {
        var db = new FakeDb();
        var historyTable = new DataTable();
        historyTable.Columns.Add("id", typeof(long));
        historyTable.Columns.Add("role", typeof(string));
        historyTable.Columns.Add("content", typeof(string));
        historyTable.Columns.Add("created_at", typeof(DateTime));
        db.EnqueueQueryResult(historyTable);

        var ai = new Mock<IAIProvider>();
        ai.SetupGet(x => x.IsConfigured).Returns(false);

        var knowledge = new Mock<IKnowledgeService>();
        knowledge.Setup(x => x.SearchAsync(It.IsAny<string>(), It.IsAny<long>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync("");

        var tools = new Mock<IToolDispatcher>();

        var orchestrator = new AssistantOrchestrator(
            ai.Object,
            knowledge.Object,
            tools.Object,
            new ConversationContextService(TestContextFactory.CreateDbProvider(db).Object),
            Options.Create(new ApplicationEnvironmentAI()));

        var response = await orchestrator.ChatAsync(
            new AssistantChatRequest
            {
                message = "That didn't help, still not working",
                context = new AssistantClientContext { screenId = "payments", language = "en" }
            },
            new AssistantUserContext { OrganisationId = 26, UserId = 5, ScreenId = "payments" });

        Assert.Equal("ANSWER", response.intent);
        Assert.Contains("Raise support ticket", response.message);
        var ticketAction = Assert.Single(response.actions, a => a.type == "RAISE_TICKET");
        Assert.Equal("Payments / Billing", ticketAction.actionId);
    }
}
