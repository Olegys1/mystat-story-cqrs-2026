using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddDbContext<StoryDb>(x => x.UseSqlite("Data Source=stories.db"));
builder.Services.AddMediatR(x => x.RegisterServicesFromAssemblyContaining<Program>());
builder.Services.AddSingleton<IValidator<CreateStory>, StoryValidator>();
builder.Services.AddSingleton<IValidator<AddPart>, PartValidator>();
builder.Services.AddSignalR();
builder.Services.AddHostedService<RoundWorker>();
var app = builder.Build();
using (var scope = app.Services.CreateScope())
    scope.ServiceProvider.GetRequiredService<StoryDb>().Database.EnsureCreated();
app.MapGet("/stories", (ISender sender) => sender.Send(new ListStories()));
app.MapPost("/stories", async (CreateStory command, ISender sender, IValidator<CreateStory> validator) =>
{
    var check = await validator.ValidateAsync(command);
    return check.IsValid ? Results.Ok(await sender.Send(command)) : Results.ValidationProblem(check.ToDictionary());
});
app.MapGet("/stories/{id:guid}/branches", (Guid id, ISender sender) => sender.Send(new ListBranches(id)));
app.MapPost("/branches/{id:guid}/fork", async (Guid id, NameInput input, ISender sender) =>
    await sender.Send(new ForkBranch(id, input.Name)) is { } branch ? Results.Ok(branch) : Results.NotFound());
app.MapGet("/branches/{id:guid}/parts", (Guid id, ISender sender) => sender.Send(new ListParts(id)));
app.MapPost("/branches/{id:guid}/parts", async (Guid id, PartInput input, ISender sender, IValidator<AddPart> validator) =>
{
    var command = new AddPart(id, input.Author, input.Text);
    var check = await validator.ValidateAsync(command);
    if (!check.IsValid) return Results.ValidationProblem(check.ToDictionary());
    return await sender.Send(command) is { } part ? Results.Ok(part) : Results.NotFound();
});
app.MapPost("/parts/{id:guid}/votes", async (Guid id, VoteInput input, ISender sender) =>
    await sender.Send(new VotePart(id, input.Voter, input.Value)) is { } part ? Results.Ok(part) : Results.BadRequest());
app.MapPost("/branches/{id:guid}/rounds", async (Guid id, RoundInput input, ISender sender) =>
    await sender.Send(new OpenRound(id, input.Minutes)) is { } round ? Results.Ok(round) : Results.BadRequest());
app.MapPost("/branches/{id:guid}/merges", async (Guid id, MergeInput input, ISender sender) =>
    await sender.Send(new CreateMerge(id, input.TargetId, input.Username)) is { } merge ? Results.Ok(merge) : Results.BadRequest());
app.MapPost("/merges/{id:guid}/votes", async (Guid id, MergeVoteInput input, ISender sender) =>
    await sender.Send(new VoteMerge(id, input.Username, input.Approve)) is { } merge ? Results.Ok(merge) : Results.BadRequest());
app.MapHub<StoryHub>("/events");
app.MapLibrary();
app.Run();

public class StoryHub : Hub;
public class StoryDb(DbContextOptions<StoryDb> options) : DbContext(options)
{
    public DbSet<Story> Stories => Set<Story>();
    public DbSet<Branch> Branches => Set<Branch>();
    public DbSet<Part> Parts => Set<Part>();
    public DbSet<Vote> Votes => Set<Vote>();
    public DbSet<Round> Rounds => Set<Round>();
    public DbSet<Author> Authors => Set<Author>();
    public DbSet<Merge> Merges => Set<Merge>();
    public DbSet<MergeVote> MergeVotes => Set<MergeVote>();
    public DbSet<Book> Books => Set<Book>();
    public DbSet<BookHistory> BookHistory => Set<BookHistory>();
    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<Vote>().HasIndex(x => new { x.PartId, x.Voter }).IsUnique();
        model.Entity<MergeVote>().HasIndex(x => new { x.MergeId, x.Username }).IsUnique();
        model.Entity<Author>().HasIndex(x => x.Username).IsUnique();
    }
}
public class Story
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public Guid RootBranchId { get; set; }
}
public class Branch
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid StoryId { get; set; }
    public Guid? ParentBranchId { get; set; }
    public string Title { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public bool IsActive { get; set; } = true;
}
public class Part
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid BranchId { get; set; }
    public string Author { get; set; } = "";
    public string Text { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public string Status { get; set; } = "Pending";
    public int VotesUp { get; set; }
    public int VotesDown { get; set; }
    public DateTime? PromotedAt { get; set; }
}
public class Vote
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid PartId { get; set; }
    public string Voter { get; set; } = "";
    public int Value { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
public class Round
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid BranchId { get; set; }
    public DateTime StartAt { get; set; } = DateTime.UtcNow;
    public DateTime EndAt { get; set; }
    public bool IsClosed { get; set; }
}
public class Author
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Username { get; set; } = "";
    public int Reputation { get; set; }
}
public class Merge
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid SourceId { get; set; }
    public Guid TargetId { get; set; }
    public string Status { get; set; } = "Pending";
    public int Approvals { get; set; }
    public int Rejections { get; set; }
}
public class MergeVote
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid MergeId { get; set; }
    public string Username { get; set; } = "";
    public bool Approve { get; set; }
}
public record NameInput(string Name);
public record PartInput(string Author, string Text);
public record VoteInput(string Voter, int Value);
public record RoundInput(int Minutes);
public record MergeInput(Guid TargetId, string Username);
public record MergeVoteInput(string Username, bool Approve);
public record ListStories : IRequest<List<Story>>;
public record ListBranches(Guid StoryId) : IRequest<List<Branch>>;
public record ListParts(Guid BranchId) : IRequest<List<Part>>;
public record CreateStory(string Title, string Description) : IRequest<Story>;
public record ForkBranch(Guid Id, string Name) : IRequest<Branch?>;
public record AddPart(Guid BranchId, string Author, string Text) : IRequest<Part?>;
public record VotePart(Guid Id, string Voter, int Value) : IRequest<Part?>;
public record OpenRound(Guid BranchId, int Minutes) : IRequest<Round?>;
public record CreateMerge(Guid SourceId, Guid TargetId, string Username) : IRequest<Merge?>;
public record VoteMerge(Guid Id, string Username, bool Approve) : IRequest<Merge?>;
public class StoryValidator : AbstractValidator<CreateStory>
{
    public StoryValidator() { RuleFor(x => x.Title).NotEmpty().MaximumLength(120); }
}
public class PartValidator : AbstractValidator<AddPart>
{
    public PartValidator()
    {
        RuleFor(x => x.Author).NotEmpty();
        RuleFor(x => x.Text).NotEmpty().MaximumLength(5000);
    }
}
public class ListStoriesHandler(StoryDb db) : IRequestHandler<ListStories, List<Story>>
{
    public Task<List<Story>> Handle(ListStories request, CancellationToken ct) => db.Stories.OrderByDescending(x => x.CreatedAt).ToListAsync(ct);
}
public class ListBranchesHandler(StoryDb db) : IRequestHandler<ListBranches, List<Branch>>
{
    public Task<List<Branch>> Handle(ListBranches request, CancellationToken ct) =>
        db.Branches.Where(x => x.StoryId == request.StoryId).OrderBy(x => x.CreatedAt).ToListAsync(ct);
}
public class ListPartsHandler(StoryDb db) : IRequestHandler<ListParts, List<Part>>
{
    public Task<List<Part>> Handle(ListParts request, CancellationToken ct) =>
        db.Parts.Where(x => x.BranchId == request.BranchId).OrderBy(x => x.CreatedAt).ToListAsync(ct);
}
public class CreateStoryHandler(StoryDb db) : IRequestHandler<CreateStory, Story>
{
    public async Task<Story> Handle(CreateStory request, CancellationToken ct)
    {
        var story = new Story { Title = request.Title, Description = request.Description };
        var branch = new Branch { StoryId = story.Id, Title = "Main" };
        story.RootBranchId = branch.Id;
        db.Stories.Add(story);
        db.Branches.Add(branch);
        await db.SaveChangesAsync(ct);
        return story;
    }
}
public class ForkBranchHandler(StoryDb db) : IRequestHandler<ForkBranch, Branch?>
{
    public async Task<Branch?> Handle(ForkBranch request, CancellationToken ct)
    {
        var parent = await db.Branches.FindAsync([request.Id], ct);
        if (parent is null || !parent.IsActive || string.IsNullOrWhiteSpace(request.Name)) return null;
        var branch = new Branch { StoryId = parent.StoryId, ParentBranchId = parent.Id, Title = request.Name };
        db.Branches.Add(branch);
        await db.SaveChangesAsync(ct);
        return branch;
    }
}
public class AddPartHandler(StoryDb db, IHubContext<StoryHub> hub) : IRequestHandler<AddPart, Part?>
{
    public async Task<Part?> Handle(AddPart request, CancellationToken ct)
    {
        if (!await db.Branches.AnyAsync(x => x.Id == request.BranchId && x.IsActive, ct)) return null;
        var part = new Part { BranchId = request.BranchId, Author = request.Author, Text = request.Text };
        if (!await db.Authors.AnyAsync(x => x.Username == request.Author, ct)) db.Authors.Add(new Author { Username = request.Author });
        db.Parts.Add(part);
        await db.SaveChangesAsync(ct);
        await hub.Clients.All.SendAsync("partAdded", part, ct);
        return part;
    }
}
public static class Promotion
{
    public static async Task Accept(StoryDb db, Part part, CancellationToken ct)
    {
        part.Status = "Accepted";
        part.PromotedAt = DateTime.UtcNow;
        (await db.Authors.FirstAsync(x => x.Username == part.Author, ct)).Reputation++;
    }
}
public class VotePartHandler(StoryDb db, IHubContext<StoryHub> hub) : IRequestHandler<VotePart, Part?>
{
    public async Task<Part?> Handle(VotePart request, CancellationToken ct)
    {
        var part = await db.Parts.FindAsync([request.Id], ct);
        if (part is null || part.Status != "Pending" || string.IsNullOrWhiteSpace(request.Voter) ||
            request.Value is not (1 or -1) || await db.Votes.AnyAsync(x => x.PartId == request.Id && x.Voter == request.Voter, ct)) return null;
        db.Votes.Add(new Vote { PartId = request.Id, Voter = request.Voter, Value = request.Value });
        if (request.Value == 1) part.VotesUp++; else part.VotesDown++;
        if (part.VotesUp - part.VotesDown >= 5) await Promotion.Accept(db, part, ct);
        await db.SaveChangesAsync(ct);
        await hub.Clients.All.SendAsync("partUpdated", part, ct);
        return part;
    }
}
public class OpenRoundHandler(StoryDb db) : IRequestHandler<OpenRound, Round?>
{
    public async Task<Round?> Handle(OpenRound request, CancellationToken ct)
    {
        if (request.Minutes < 1 || !await db.Branches.AnyAsync(x => x.Id == request.BranchId && x.IsActive, ct) ||
            await db.Rounds.AnyAsync(x => x.BranchId == request.BranchId && !x.IsClosed, ct)) return null;
        var round = new Round { BranchId = request.BranchId, EndAt = DateTime.UtcNow.AddMinutes(request.Minutes) };
        db.Rounds.Add(round);
        await db.SaveChangesAsync(ct);
        return round;
    }
}
public class RoundWorker(IServiceScopeFactory scopes, ILogger<RoundWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                using var scope = scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<StoryDb>();
                var hub = scope.ServiceProvider.GetRequiredService<IHubContext<StoryHub>>();
                var rounds = await db.Rounds.Where(x => !x.IsClosed && x.EndAt <= DateTime.UtcNow).ToListAsync(ct);
                foreach (var round in rounds)
                {
                    var best = await db.Parts.Where(x => x.BranchId == round.BranchId && x.Status == "Pending" && x.CreatedAt >= round.StartAt)
                        .OrderByDescending(x => x.VotesUp - x.VotesDown).FirstOrDefaultAsync(ct);
                    if (best is not null && best.VotesUp > best.VotesDown)
                    {
                        await Promotion.Accept(db, best, ct);
                        await hub.Clients.All.SendAsync("partUpdated", best, ct);
                    }
                    round.IsClosed = true;
                }
                await db.SaveChangesAsync(ct);
            }
            catch (Exception error) { logger.LogError(error, "Round failed"); }
            await Task.Delay(TimeSpan.FromSeconds(10), ct);
        }
    }
}
public class CreateMergeHandler(StoryDb db) : IRequestHandler<CreateMerge, Merge?>
{
    public async Task<Merge?> Handle(CreateMerge request, CancellationToken ct)
    {
        var source = await db.Branches.FindAsync([request.SourceId], ct);
        var target = await db.Branches.FindAsync([request.TargetId], ct);
        if (source is null || target is null || source.Id == target.Id || source.StoryId != target.StoryId ||
            !await db.Authors.AnyAsync(x => x.Username == request.Username && x.Reputation > 0, ct)) return null;
        var merge = new Merge { SourceId = source.Id, TargetId = target.Id };
        db.Merges.Add(merge);
        await db.SaveChangesAsync(ct);
        return merge;
    }
}
public class VoteMergeHandler(StoryDb db) : IRequestHandler<VoteMerge, Merge?>
{
    public async Task<Merge?> Handle(VoteMerge request, CancellationToken ct)
    {
        var merge = await db.Merges.FindAsync([request.Id], ct);
        if (merge is null || merge.Status != "Pending" || !await db.Authors.AnyAsync(x => x.Username == request.Username, ct) ||
            await db.MergeVotes.AnyAsync(x => x.MergeId == request.Id && x.Username == request.Username, ct)) return null;
        db.MergeVotes.Add(new MergeVote { MergeId = request.Id, Username = request.Username, Approve = request.Approve });
        if (request.Approve) merge.Approvals++; else merge.Rejections++;
        if (merge.Rejections >= 2) merge.Status = "Rejected";
        if (merge.Approvals >= 2)
        {
            var parts = await db.Parts.Where(x => x.BranchId == merge.SourceId && x.Status == "Accepted").ToListAsync(ct);
            foreach (var part in parts)
                db.Parts.Add(new Part { BranchId = merge.TargetId, Author = part.Author, Text = part.Text, Status = "Accepted", PromotedAt = DateTime.UtcNow });
            merge.Status = "Accepted";
        }
        await db.SaveChangesAsync(ct);
        return merge;
    }
}
