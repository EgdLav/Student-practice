namespace Up321.Contracts;

public static class Validation
{
    private static bool Text(string? text, int max) =>
        !string.IsNullOrWhiteSpace(text) && text.Trim().Length <= max && !text.Any(char.IsControl);

    public static string? Check(StudentInput input) => input switch
    {
        { Id: <= 0 } => "Регистрационный номер должен быть положительным целым числом.",
        _ when !Text(input.Surname, 150) => "Введите фамилию и инициалы (до 150 символов).",
        _ when !Text(input.ProgramCode, 50) => "Выберите направление подготовки.",
        _ => null
    };

    public static string? Check(SubjectInput input) => input switch
    {
        { Code: <= 0 } => "Код дисциплины должен быть положительным целым числом.",
        _ when !Text(input.Name, 200) => "Введите название дисциплины (до 200 символов).",
        { Hours: <= 0 } => "Укажите положительное целое количество часов.",
        _ when !Text(input.DepartmentCode, 50) => "Выберите кафедру.",
        _ => null
    };

    public static string? Check(ExamInput input) => input switch
    {
        { Date: var date } when date.Year < 1900 || date.Year > 2100 => "Укажите дату с 1900 по 2100 год.",
        { StudentId: <= 0 } => "Выберите студента.",
        { SubjectCode: <= 0 } => "Выберите дисциплину.",
        { TeacherId: <= 0 } => "Выберите преподавателя.",
        _ when !Text(input.Room, 30) => "Введите номер аудитории (до 30 символов).",
        { Grade: < 2 or > 5 } => "Выберите оценку от 2 до 5.",
        _ => null
    };

    public static string? Check(EmployeeInput input) => input switch
    {
        { Id: <= 0 } => "Табельный номер должен быть положительным целым числом.",
        _ when !Text(input.Surname, 150) => "Введите фамилию и инициалы (до 150 символов).",
        _ when !Text(input.Job, 100) => "Введите должность (до 100 символов).",
        _ when !Text(input.DepartmentCode, 50) => "Выберите кафедру.",
        { Salary: < 0 or > 99_999_999.99m } => "Укажите зарплату от 0 до 99 999 999,99 руб.",
        _ when decimal.Round(input.Salary, 2) != input.Salary => "Укажите сумму с точностью до копеек.",
        { SupervisorId: <= 0 } => "Выберите руководителя из списка.",
        _ => null
    };
}

