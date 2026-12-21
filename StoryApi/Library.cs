using MediatR;
using Microsoft.EntityFrameworkCore;

public static class LibraryRoutes
{
    public static void MapLibrary(this WebApplication app)
    {
        app.MapGet("/books", (string? title, string? author, int? year, ISender sender) =>
            sender.Send(new SearchBooks(title, author, year)));
        app.MapPost("/books", async (BookInput input, ISender sender) =>
            await sender.Send(new AddBook(input.Title, input.Author, input.Year)) is { } book
                ? Results.Created($"/books/{book.Id}", book) : Results.BadRequest());
        app.MapPut("/books/{id:guid}", async (Guid id, BookInput input, ISender sender) =>
            await sender.Send(new UpdateBook(id, input.Title, input.Author, input.Year)) is { } book
                ? Results.Ok(book) : Results.Conflict(new { error = "Book is missing or locked." }));
        app.MapDelete("/books/{id:guid}", async (Guid id, ISender sender) =>
            await sender.Send(new DeleteBook(id)) ? Results.NoContent() : Results.Conflict(new { error = "Book is missing or locked." }));
        app.MapGet("/books/{id:guid}/history", (Guid id, ISender sender) => sender.Send(new GetBookHistory(id)));
    }
}

public class Book
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Title { get; set; } = "";
    public string Author { get; set; } = "";
    public int Year { get; set; }
    public bool IsLocked { get; set; }
}

public class BookHistory
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid BookId { get; set; }
    public string Title { get; set; } = "";
    public string Author { get; set; } = "";
    public int Year { get; set; }
    public DateTime ChangedAt { get; set; } = DateTime.UtcNow;
}

public record BookInput(string Title, string Author, int Year);
public record SearchBooks(string? Title, string? Author, int? Year) : IRequest<List<Book>>;
public record AddBook(string Title, string Author, int Year) : IRequest<Book?>;
public record UpdateBook(Guid Id, string Title, string Author, int Year) : IRequest<Book?>;
public record DeleteBook(Guid Id) : IRequest<bool>;
public record GetBookHistory(Guid Id) : IRequest<List<BookHistory>>;

public class SearchBooksHandler(StoryDb db) : IRequestHandler<SearchBooks, List<Book>>
{
    public Task<List<Book>> Handle(SearchBooks request, CancellationToken ct)
    {
        var books = db.Books.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(request.Title)) books = books.Where(x => x.Title.Contains(request.Title));
        if (!string.IsNullOrWhiteSpace(request.Author)) books = books.Where(x => x.Author.Contains(request.Author));
        if (request.Year is not null) books = books.Where(x => x.Year == request.Year);
        return books.OrderBy(x => x.Title).ToListAsync(ct);
    }
}

public class AddBookHandler(StoryDb db) : IRequestHandler<AddBook, Book?>
{
    public async Task<Book?> Handle(AddBook request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Title) || string.IsNullOrWhiteSpace(request.Author) || request.Year < 1) return null;
        var book = new Book { Title = request.Title.Trim(), Author = request.Author.Trim(), Year = request.Year };
        db.Books.Add(book);
        await db.SaveChangesAsync(ct);
        return book;
    }
}

public class UpdateBookHandler(StoryDb db) : IRequestHandler<UpdateBook, Book?>
{
    public async Task<Book?> Handle(UpdateBook request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Title) || string.IsNullOrWhiteSpace(request.Author) || request.Year < 1) return null;
        var claimed = await db.Books.Where(x => x.Id == request.Id && !x.IsLocked)
            .ExecuteUpdateAsync(x => x.SetProperty(b => b.IsLocked, true), ct);
        if (claimed == 0) return null;
        try
        {
            var book = await db.Books.FindAsync([request.Id], ct);
            if (book is null) return null;
            db.BookHistory.Add(new BookHistory
            {
                BookId = book.Id, Title = book.Title, Author = book.Author, Year = book.Year
            });
            book.Title = request.Title.Trim();
            book.Author = request.Author.Trim();
            book.Year = request.Year;
            book.IsLocked = false;
            await db.SaveChangesAsync(ct);
            return book;
        }
        finally
        {
            await db.Books.Where(x => x.Id == request.Id && x.IsLocked)
                .ExecuteUpdateAsync(x => x.SetProperty(b => b.IsLocked, false), ct);
        }
    }
}

public class DeleteBookHandler(StoryDb db) : IRequestHandler<DeleteBook, bool>
{
    public async Task<bool> Handle(DeleteBook request, CancellationToken ct) =>
        await db.Books.Where(x => x.Id == request.Id && !x.IsLocked).ExecuteDeleteAsync(ct) == 1;
}

public class GetBookHistoryHandler(StoryDb db) : IRequestHandler<GetBookHistory, List<BookHistory>>
{
    public Task<List<BookHistory>> Handle(GetBookHistory request, CancellationToken ct) =>
        db.BookHistory.AsNoTracking().Where(x => x.BookId == request.Id).OrderByDescending(x => x.ChangedAt).ToListAsync(ct);
}
