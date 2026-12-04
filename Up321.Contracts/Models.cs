namespace Up321.Contracts;

public enum Section { Students, Exams, Subjects, Employees }
public enum Operation { View, Add, Edit, Delete }

public static class Roles
{
    public const string Student = "student";
    public const string Teacher = "teacher";
    public const string Head = "head";
    public const string Admin = "admin";

    public static string Caption(string role) => role switch
    {
        Teacher => "Преподаватель",
        Head => "Заведующий кафедрой",
        Admin => "Администратор",
        _ => "Студент · гостевой вход"
    };

    public static bool Allows(string? role, Section section, Operation operation) => role switch
    {
        Admin => true,
        Head => section switch
        {
            Section.Employees => operation == Operation.View,
            Section.Subjects => operation is Operation.View or Operation.Edit,
            _ => true
        },
        Teacher => section != Section.Employees && (operation == Operation.View ||
            (section == Section.Exams && operation == Operation.Edit)),
        Student => section != Section.Employees && operation == Operation.View,
        _ => false
    };
}

public sealed record SignIn(string Login, string Password);
public sealed record UserSession(string Login, string Role);
public sealed record ApiError(string Message);
public sealed record Edit<TKey, TInput>(TKey Key, TInput Input);
public sealed record Choice<T>(T Id, string Label)
{
    public override string ToString() => Label;
}

public sealed record StudentInput(int Id, string Surname, string ProgramCode);
public sealed record StudentRow(int Id, string Surname, string ProgramCode, string Program);
public sealed record ExamKey(DateOnly Date, int SubjectCode, int StudentId);
public sealed record ExamInput(DateOnly Date, int SubjectCode, int StudentId, int TeacherId, string Room, int Grade);
public sealed record ExamRow(DateOnly Date, int SubjectCode, string Subject, int StudentId, string Student,
    int TeacherId, string Teacher, string Room, int Grade)
{
    public ExamKey Key => new(Date, SubjectCode, StudentId);
}

public sealed record SubjectInput(int Code, string Name, int Hours, string DepartmentCode);
public sealed record SubjectRow(int Code, string Name, int Hours, string DepartmentCode, string Department);

public sealed record EmployeeInput(int Id, string Surname, string Job, string DepartmentCode,
    decimal Salary, int? SupervisorId);
public sealed record EmployeeRow(int Id, string Surname, string Job, string DepartmentCode,
    string Department, decimal Salary, int? SupervisorId, string? Supervisor);

public sealed record ExamOptions(IReadOnlyList<Choice<int>> Students,
    IReadOnlyList<Choice<int>> Subjects, IReadOnlyList<Choice<int>> Teachers);

