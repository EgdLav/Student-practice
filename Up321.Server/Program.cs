using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Npgsql;
using Up321.Contracts;
using Up321.Server;

var builder = WebApplication.CreateBuilder(args.Where(a => a != "--seed-demo").ToArray());
builder.Configuration.AddJsonFile("appsettings.Local.json", optional: true)
    .AddEnvironmentVariables();
var connectionString = builder.Configuration.GetConnectionString("Up321")
    ?? throw new InvalidOperationException("Не задано подключение к базе up321 в PostgreSQL.");
var database = new NpgsqlConnectionStringBuilder(connectionString);
if (!string.Equals(database.Database, "up321", StringComparison.Ordinal))
    throw new InvalidOperationException("Приложение работает с базой up321.");

builder.Services.AddSingleton(_ => NpgsqlDataSource.Create(connectionString));
builder.Services.AddSingleton<SchoolStore>();
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(options =>
{
    options.Cookie.Name = "Up321.Session";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.ExpireTimeSpan = TimeSpan.FromHours(8);
    options.Events.OnRedirectToLogin = context =>
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return Task.CompletedTask;
    };
    options.Events.OnRedirectToAccessDenied = context =>
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return Task.CompletedTask;
    };
});
builder.Services.AddAuthorization();

await using var app = builder.Build();
var dataSource = app.Services.GetRequiredService<NpgsqlDataSource>();

if (args.Contains("--seed-demo"))
{
    await DatabaseSetup.SeedAsync(dataSource, builder.Configuration["UP321_DEMO_PASSWORD"] ?? "");
    Console.WriteLine("Учебные учётные записи подготовлены.");
    return;
}

app.UseExceptionHandler(errorApp => errorApp.Run(async context =>
{
    var failure = context.Features.Get<Microsoft.AspNetCore.Diagnostics.IExceptionHandlerFeature>()?.Error;
    var (status, message) = failure switch
    {
        PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } =>
            (409, "Запись с таким ключом уже существует."),
        PostgresException { SqlState: PostgresErrorCodes.ForeignKeyViolation } when context.Request.Path.Value?.EndsWith("/delete") == true =>
            (409, "Запись используется в связанных таблицах. Сначала обработайте зависимые записи."),
        PostgresException { SqlState: PostgresErrorCodes.ForeignKeyViolation } =>
            (409, "Одна из выбранных записей больше недоступна. Обновите список и попробуйте снова."),
        PostgresException { SqlState: PostgresErrorCodes.CheckViolation or PostgresErrorCodes.NumericValueOutOfRange or PostgresErrorCodes.NotNullViolation } =>
            (400, "Данные не прошли проверку PostgreSQL."),
        PostgresException { SqlState: PostgresErrorCodes.UndefinedTable or PostgresErrorCodes.InsufficientPrivilege } =>
            (503, "В базе up321 не подготовлены таблицы или права приложения."),
        BadHttpRequestException => (400, "Проверьте формат заполненных полей."),
        NpgsqlException or TimeoutException => (503, "Нет соединения с PostgreSQL. Проверьте сервер и параметры подключения."),
        _ => (500, "Операцию завершить не удалось. Попробуйте снова.")
    };
    context.Response.StatusCode = status;
    await context.Response.WriteAsJsonAsync(new ApiError(message));
}));
app.UseAuthentication();
app.UseAuthorization();

var api = app.MapGroup("/api");
api.MapGet("/health", async (CancellationToken ct) =>
{
    await using var check = dataSource.CreateCommand("""
        SELECT CASE WHEN to_regclass('public.exams') IS NOT NULL
                          AND to_regclass('up321_app.users') IS NOT NULL
                    THEN current_setting('server_version_num')::int / 10000
               END
        """);
    if (await check.ExecuteScalarAsync(ct) is not int version)
        return Results.Json(new ApiError("В базе up321 отсутствуют таблицы экзаменов или учётных записей. Проверьте восстановление бэкапа."), statusCode: 503);
    if (version < 16)
        return Results.Json(new ApiError("Для приложения требуется PostgreSQL 16 или новее."), statusCode: 503);
    return Results.Ok(new { Database = database.Database, PostgreSql = version });
});
api.MapPost("/login", async (SignIn input, SchoolStore store, HttpContext context, CancellationToken ct) =>
{
    var session = await store.SignInAsync(input, ct);
    return session is null
        ? Results.Json(new ApiError("Неверный логин или пароль."), statusCode: 401)
        : await StartSession(context, session);
});
api.MapPost("/student", (HttpContext context, CancellationToken _) =>
    StartSession(context, new UserSession("guest", Roles.Student)));
api.MapPost("/logout", async (HttpContext context) =>
{
    await context.SignOutAsync();
    return Results.NoContent();
});

var secured = api.MapGroup("").RequireAuthorization();
DirectoryRoutes.Register<StudentRow, StudentInput, int>(secured, "students", Section.Students,
    (s, ct) => s.Students(ct), Validation.Check,
    (s, x, ct) => s.SaveStudent(x, null, ct), (s, k, x, ct) => s.SaveStudent(x with { Id = k }, k, ct),
    (s, k, ct) => s.DeleteStudent(k, ct));
DirectoryRoutes.Register<SubjectRow, SubjectInput, int>(secured, "subjects", Section.Subjects,
    (s, ct) => s.Subjects(ct), Validation.Check,
    (s, x, ct) => s.SaveSubject(x, null, ct), (s, k, x, ct) => s.SaveSubject(x with { Code = k }, k, ct),
    (s, k, ct) => s.DeleteSubject(k, ct));
DirectoryRoutes.Register<EmployeeRow, EmployeeInput, int>(secured, "employees", Section.Employees,
    (s, ct) => s.Employees(ct), Validation.Check,
    (s, x, ct) => s.SaveEmployee(x, null, ct), (s, k, x, ct) => s.SaveEmployee(x with { Id = k }, k, ct),
    (s, k, ct) => s.DeleteEmployee(k, ct));
DirectoryRoutes.Register<ExamRow, ExamInput, ExamKey>(secured, "exams", Section.Exams,
    (s, ct) => s.Exams(ct), Validation.Check,
    (s, x, ct) => s.SaveExam(x, null, ct), (s, k, x, ct) => s.SaveExam(x, k, ct),
    (s, k, ct) => s.DeleteExam(k, ct));

secured.MapGet("/students/options", (SchoolStore store, CancellationToken ct) => store.Programs(ct))
    .AddEndpointFilter(DirectoryRoutes.Permission(Section.Students, Operation.Edit));
secured.MapGet("/subjects/options", (SchoolStore store, CancellationToken ct) => store.Departments(ct))
    .AddEndpointFilter(DirectoryRoutes.Permission(Section.Subjects, Operation.Edit));
secured.MapGet("/employees/options", (SchoolStore store, CancellationToken ct) => store.Departments(ct))
    .AddEndpointFilter(DirectoryRoutes.Permission(Section.Employees, Operation.Edit));
secured.MapGet("/exams/options", (SchoolStore store, CancellationToken ct) => store.ExamChoices(ct))
    .AddEndpointFilter(DirectoryRoutes.Permission(Section.Exams, Operation.Edit));

await app.RunAsync();

static async Task<IResult> StartSession(HttpContext context, UserSession session)
{
    var identity = new ClaimsIdentity(
        [new(ClaimTypes.Name, session.Login), new(ClaimTypes.Role, session.Role)],
        CookieAuthenticationDefaults.AuthenticationScheme);
    await context.SignInAsync(new ClaimsPrincipal(identity));
    return Results.Ok(session);
}

