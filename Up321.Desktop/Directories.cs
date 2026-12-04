using System.Globalization;
using Up321.Contracts;

namespace Up321.Desktop;

internal sealed class Directories(MainWindow window, SchoolApi api, string role)
{
    private const string DateFormat = "dd.MM.yyyy";

    public IEnumerable<(Section Section, string Title, Func<Task> Open)> All()
    {
        yield return (Section.Students, "Студенты", OpenStudents);
        yield return (Section.Exams, "Экзамены", OpenExams);
        yield return (Section.Subjects, "Дисциплины", OpenSubjects);
        yield return (Section.Employees, "Сотрудники", OpenEmployees);
    }

    private Task OpenStudents() => Show(new DirectoryPage<StudentRow, StudentInput, int>(
        window, api, role, Section.Students, "students", "Студенты", "Фамилия, номер, направление",
        [new("Рег. номер", nameof(StudentRow.Id), 128),
         new("Фамилия и инициалы", nameof(StudentRow.Surname), -1),
         new("Код направления", nameof(StudentRow.ProgramCode), 150),
         new("Направление подготовки", nameof(StudentRow.Program), -1.6)],
        [new("Все направления", r => r.ProgramCode)],
        r => $"{r.Id} {r.Surname} {r.ProgramCode} {r.Program}", r => r.Id,
        r => $"{r.Surname} · {r.Id}", StudentEditor));

    private Task OpenExams() => Show(new DirectoryPage<ExamRow, ExamInput, ExamKey>(
        window, api, role, Section.Exams, "exams", "Экзамены", "Студент, предмет, дата",
        [new("Дата", nameof(ExamRow.Date), 105, $"{{0:{DateFormat}}}"),
         new("Студент", nameof(ExamRow.Student), -1.05),
         new("Дисциплина", nameof(ExamRow.Subject), -1.45),
         new("Оценка", nameof(ExamRow.Grade), 90),
         new("Аудитория", nameof(ExamRow.Room), 116),
         new("Преподаватель", nameof(ExamRow.Teacher), -1.05)],
        [new("Все дисциплины", r => r.Subject), new("Все оценки", r => r.Grade.ToString(CultureInfo.InvariantCulture))],
        r => $"{r.Student} {r.StudentId} {r.Subject} {r.SubjectCode} {r.Date.ToString(DateFormat)} {r.Date:yyyy-MM-dd} {r.Room} {r.Teacher} {r.Grade}",
        r => r.Key, r => $"{r.Date.ToString(DateFormat)} · {r.Subject} · {r.Student}", ExamEditor));

    private Task OpenSubjects() => Show(new DirectoryPage<SubjectRow, SubjectInput, int>(
        window, api, role, Section.Subjects, "subjects", "Дисциплины", "Название, код, кафедра",
        [new("Код", nameof(SubjectRow.Code), 82),
         new("Дисциплина", nameof(SubjectRow.Name), -1.35),
         new("Часы", nameof(SubjectRow.Hours), 90),
         new("Кафедра", nameof(SubjectRow.Department), -1)],
        [new("Все кафедры", r => r.Department)],
        r => $"{r.Code} {r.Name} {r.Hours} {r.DepartmentCode} {r.Department}",
        r => r.Code, r => $"{r.Name} · {r.Code}", SubjectEditor));

    private Task OpenEmployees() => Show(new DirectoryPage<EmployeeRow, EmployeeInput, int>(
        window, api, role, Section.Employees, "employees", "Сотрудники", "Фамилия, табельный номер, должность",
        [new("Таб. номер", nameof(EmployeeRow.Id), 122),
         new("Фамилия и инициалы", nameof(EmployeeRow.Surname), -1),
         new("Должность", nameof(EmployeeRow.Job), -0.85),
         new("Кафедра", nameof(EmployeeRow.Department), -1.25),
         new("Зарплата, ₽", nameof(EmployeeRow.Salary), 128, "{0:N2}"),
         new("Руководитель", nameof(EmployeeRow.Supervisor), -1)],
        [new("Все кафедры", r => r.Department), new("Все должности", r => r.Job)],
        r => $"{r.Id} {r.Surname} {r.Job} {r.Department} {r.DepartmentCode} {r.Supervisor}",
        r => r.Id, r => $"{r.Surname} · {r.Id}", EmployeeEditor));

    private async Task Show<TRow, TInput, TKey>(DirectoryPage<TRow, TInput, TKey> page) where TRow : class
    {
        window.Display(page);
        await page.RefreshAsync();
    }

    private async Task<EditForm<StudentInput>> StudentEditor(StudentRow? row)
    {
        var programs = await api.GetAsync<List<Choice<string>>>("students/options");
        var form = new EditForm<StudentInput>();
        var id = form.Field("Регистрационный номер", row?.Id.ToString(), 10, row is not null);
        var name = form.Field("Фамилия и инициалы", row?.Surname, 150);
        var program = form.Select("Направление подготовки", programs, programs.Find(p => p.Id == row?.ProgramCode));
        form.Read = () => Checked(new StudentInput(
            EditForm<StudentInput>.Integer(id, "Введите регистрационный номер целым числом."), name.Text ?? "",
            EditForm<StudentInput>.Selected<string>(program, "Выберите направление подготовки.")), Validation.Check);
        return form;
    }

    private async Task<EditForm<SubjectInput>> SubjectEditor(SubjectRow? row)
    {
        var departments = await api.GetAsync<List<Choice<string>>>("subjects/options");
        var form = new EditForm<SubjectInput>();
        var id = form.Field("Код дисциплины", row?.Code.ToString(), 10, row is not null);
        var name = form.Field("Название дисциплины", row?.Name, 200);
        var hours = form.Field("Количество часов", row?.Hours.ToString(), 10);
        var department = form.Select("Кафедра", departments, departments.Find(d => d.Id == row?.DepartmentCode));
        form.Read = () => Checked(new SubjectInput(
            EditForm<SubjectInput>.Integer(id, "Введите код дисциплины целым числом."), name.Text ?? "",
            EditForm<SubjectInput>.Integer(hours, "Введите количество часов целым числом."),
            EditForm<SubjectInput>.Selected<string>(department, "Выберите кафедру.")), Validation.Check);
        return form;
    }

    private async Task<EditForm<ExamInput>> ExamEditor(ExamRow? row)
    {
        var options = await api.GetAsync<ExamOptions>("exams/options");
        var form = new EditForm<ExamInput>();
        var date = form.Field("Дата экзамена", row?.Date.ToString(DateFormat), 10, placeholder: "ДД.ММ.ГГГГ");
        var student = form.Select("Студент", options.Students, options.Students.FirstOrDefault(s => s.Id == row?.StudentId));
        var subject = form.Select("Дисциплина", options.Subjects, options.Subjects.FirstOrDefault(s => s.Id == row?.SubjectCode));
        var teacher = form.Select("Преподаватель", options.Teachers, options.Teachers.FirstOrDefault(s => s.Id == row?.TeacherId));
        var room = form.Field("Аудитория", row?.Room, 30);
        var grades = Enumerable.Range(2, 4).Select(g => new Choice<int>(g, g.ToString())).ToArray();
        var grade = form.Select("Оценка", grades, grades.FirstOrDefault(g => g.Id == row?.Grade));
        form.Read = () =>
        {
            if (!DateOnly.TryParseExact(date.Text?.Trim(), DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
                throw new FormatException("Введите существующую дату в формате ДД.ММ.ГГГГ.");
            return Checked(new ExamInput(parsed,
                EditForm<ExamInput>.Selected<int>(subject, "Выберите дисциплину."),
                EditForm<ExamInput>.Selected<int>(student, "Выберите студента."),
                EditForm<ExamInput>.Selected<int>(teacher, "Выберите преподавателя."),
                room.Text ?? "", EditForm<ExamInput>.Selected<int>(grade, "Выберите оценку.")), Validation.Check);
        };
        return form;
    }

    private async Task<EditForm<EmployeeInput>> EmployeeEditor(EmployeeRow? row)
    {
        var departments = await api.GetAsync<List<Choice<string>>>("employees/options");
        var employees = await api.GetAsync<List<EmployeeRow>>("employees");
        var supervisors = new List<Choice<int?>> { new(null, "Без руководителя") };
        supervisors.AddRange(employees.Select(e => new Choice<int?>(e.Id, $"{e.Surname} · {e.Id}")));
        var form = new EditForm<EmployeeInput>();
        var id = form.Field("Табельный номер", row?.Id.ToString(), 10, row is not null);
        var name = form.Field("Фамилия и инициалы", row?.Surname, 150);
        var job = form.Field("Должность", row?.Job, 100);
        var department = form.Select("Кафедра", departments, departments.Find(d => d.Id == row?.DepartmentCode));
        var salary = form.Field("Зарплата, ₽", row?.Salary.ToString("0.00"), 12);
        var supervisor = form.Select("Руководитель", supervisors, supervisors.Find(e => e.Id == row?.SupervisorId));
        form.Read = () => Checked(new EmployeeInput(
            EditForm<EmployeeInput>.Integer(id, "Введите табельный номер целым числом."), name.Text ?? "", job.Text ?? "",
            EditForm<EmployeeInput>.Selected<string>(department, "Выберите кафедру."), EditForm<EmployeeInput>.Money(salary),
            EditForm<EmployeeInput>.Selected<int?>(supervisor, "Выберите руководителя или «Без руководителя».")), Validation.Check);
        return form;
    }

    private static T Checked<T>(T input, Func<T, string?> validate) =>
        validate(input) is { } failure ? throw new FormatException(failure) : input;
}

