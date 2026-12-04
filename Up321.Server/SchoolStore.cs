using Npgsql;
using NpgsqlTypes;
using Up321.Contracts;

namespace Up321.Server;

internal sealed class SchoolStore(NpgsqlDataSource db)
{
    public async Task<UserSession?> SignInAsync(SignIn input, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(input.Login) || input.Login.Length > 80 ||
            string.IsNullOrEmpty(input.Password) || input.Password.Length > 200)
            return null;

        var login = input.Login.Trim().ToLowerInvariant();
        var records = await ReadAsync("""
            SELECT role, password_salt, password_hash FROM up321_app.users WHERE login = @login
            """, r => (Role: r.GetString(0), Salt: r.GetFieldValue<byte[]>(1), Hash: r.GetFieldValue<byte[]>(2)),
            ct, ("login", login));
        var record = records.SingleOrDefault();
        var hash = DatabaseSetup.Hash(input.Password, record.Salt ?? new byte[16]);
        return record.Hash is not null &&
            System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(hash, record.Hash)
            ? new UserSession(login, record.Role) : null;
    }

    public Task<List<StudentRow>> Students(CancellationToken ct) => ReadAsync("""
        SELECT s.student_id, s.surname, p.program_code, p.program_name
        FROM public.students s JOIN public.degree_programs p USING (program_code)
        ORDER BY s.surname, s.student_id
        """, r => new StudentRow(r.GetInt32(0), r.GetString(1), r.GetString(2), r.GetString(3)), ct);

    public Task<List<SubjectRow>> Subjects(CancellationToken ct) => ReadAsync("""
        SELECT s.subject_code, s.name, s.hours, d.department_code, d.name
        FROM public.subjects s JOIN public.departments d USING (department_code)
        ORDER BY s.name, s.subject_code
        """, r => new SubjectRow(r.GetInt32(0), r.GetString(1), r.GetInt32(2), r.GetString(3), r.GetString(4)), ct);

    public Task<List<EmployeeRow>> Employees(CancellationToken ct) => ReadAsync("""
        SELECT e.employee_id, e.surname, e.job_title, d.department_code, d.name,
               e.salary, e.supervisor_id, boss.surname
        FROM public.employees e JOIN public.departments d USING (department_code)
        LEFT JOIN public.employees boss ON boss.employee_id = e.supervisor_id
        ORDER BY e.surname, e.employee_id
        """, r => new EmployeeRow(r.GetInt32(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4),
            r.GetDecimal(5), r.IsDBNull(6) ? null : r.GetInt32(6), r.IsDBNull(7) ? null : r.GetString(7)), ct);

    public Task<List<ExamRow>> Exams(CancellationToken ct) => ReadAsync("""
        SELECT e.exam_date, e.subject_code, u.name, e.student_id, s.surname,
               e.employee_id, t.surname, e.classroom, e.grade
        FROM public.exams e
        JOIN public.subjects u USING (subject_code)
        JOIN public.students s USING (student_id)
        JOIN public.employees t USING (employee_id)
        ORDER BY e.exam_date DESC, u.name, s.surname, e.student_id
        """, r => new ExamRow(r.GetFieldValue<DateOnly>(0), r.GetInt32(1), r.GetString(2), r.GetInt32(3),
            r.GetString(4), r.GetInt32(5), r.GetString(6), r.GetString(7), r.GetInt32(8)), ct);

    public Task<List<Choice<string>>> Programs(CancellationToken ct) => ReadAsync("""
        SELECT program_code, program_code || ' · ' || program_name
        FROM public.degree_programs ORDER BY program_code
        """, r => new Choice<string>(r.GetString(0), r.GetString(1)), ct);

    public Task<List<Choice<string>>> Departments(CancellationToken ct) => ReadAsync("""
        SELECT department_code, name FROM public.departments ORDER BY name
        """, r => new Choice<string>(r.GetString(0), r.GetString(1)), ct);

    public async Task<ExamOptions> ExamChoices(CancellationToken ct)
    {
        var students = await Students(ct);
        var subjects = await Subjects(ct);
        var teachers = await ReadAsync("""
            SELECT e.employee_id, e.surname || ' · ' || e.employee_id
            FROM public.employees e
            WHERE EXISTS (SELECT 1 FROM public.instructors i WHERE i.employee_id = e.employee_id)
               OR EXISTS (SELECT 1 FROM public.exams x WHERE x.employee_id = e.employee_id)
               OR e.job_title ILIKE 'преподаватель'
            ORDER BY e.surname, e.employee_id
            """, r => new Choice<int>(r.GetInt32(0), r.GetString(1)), ct);
        return new ExamOptions(
            students.Select(s => new Choice<int>(s.Id, $"{s.Surname} · {s.Id}")).ToArray(),
            subjects.Select(s => new Choice<int>(s.Code, $"{s.Name} · {s.Code}")).ToArray(),
            teachers);
    }

    public Task<int> SaveStudent(StudentInput input, int? key, CancellationToken ct) => ExecuteAsync(key is null ? """
        INSERT INTO public.students (student_id, surname, program_code) VALUES (@id, @surname, @program)
        """ : """
        UPDATE public.students SET surname = @surname, program_code = @program WHERE student_id = @id
        """, ct, ("id", key ?? input.Id), ("surname", input.Surname.Trim()), ("program", input.ProgramCode.Trim()));

    public Task<int> DeleteStudent(int key, CancellationToken ct) =>
        ExecuteAsync("DELETE FROM public.students WHERE student_id = @id", ct, ("id", key));

    public Task<int> SaveSubject(SubjectInput input, int? key, CancellationToken ct) => ExecuteAsync(key is null ? """
        INSERT INTO public.subjects (subject_code, name, hours, department_code) VALUES (@id, @name, @hours, @department)
        """ : """
        UPDATE public.subjects SET name = @name, hours = @hours, department_code = @department WHERE subject_code = @id
        """, ct, ("id", key ?? input.Code), ("name", input.Name.Trim()), ("hours", input.Hours),
        ("department", input.DepartmentCode.Trim()));

    public Task<int> DeleteSubject(int key, CancellationToken ct) =>
        ExecuteAsync("DELETE FROM public.subjects WHERE subject_code = @id", ct, ("id", key));

    public Task<int> SaveEmployee(EmployeeInput input, int? key, CancellationToken ct) => ExecuteAsync(key is null ? """
        INSERT INTO public.employees (employee_id, department_code, surname, job_title, salary, supervisor_id)
        VALUES (@id, @department, @surname, @job, @salary, @boss)
        """ : """
        UPDATE public.employees SET department_code = @department, surname = @surname,
            job_title = @job, salary = @salary, supervisor_id = @boss
        WHERE employee_id = @id
        """, ct, ("id", key ?? input.Id), ("surname", input.Surname.Trim()), ("job", input.Job.Trim()),
        ("department", input.DepartmentCode.Trim()), ("salary", input.Salary), ("boss", input.SupervisorId));

    public Task<int> DeleteEmployee(int key, CancellationToken ct) =>
        ExecuteAsync("DELETE FROM public.employees WHERE employee_id = @id", ct, ("id", key));

    public Task<int> SaveExam(ExamInput input, ExamKey? key, CancellationToken ct)
    {
        (string, object?)[] fields = [
            ("date", input.Date), ("subject", input.SubjectCode), ("student", input.StudentId),
            ("teacher", input.TeacherId), ("room", input.Room.Trim()), ("grade", input.Grade)
        ];
        if (key is null)
            return ExecuteAsync("""
                INSERT INTO public.exams (exam_date, subject_code, student_id, employee_id, classroom, grade)
                SELECT @date, @subject, @student, @teacher, @room, @grade
                WHERE EXISTS (
                    SELECT 1 FROM public.employees e WHERE e.employee_id = @teacher AND (
                        e.job_title ILIKE 'преподаватель'
                        OR EXISTS (SELECT 1 FROM public.instructors i WHERE i.employee_id = e.employee_id)
                        OR EXISTS (SELECT 1 FROM public.exams x WHERE x.employee_id = e.employee_id)
                    )
                )
                """, ct, fields);
        return ExecuteAsync("""
            UPDATE public.exams SET exam_date = @date, subject_code = @subject, student_id = @student,
                employee_id = @teacher, classroom = @room, grade = @grade
            WHERE exam_date = @oldDate AND subject_code = @oldSubject AND student_id = @oldStudent
              AND (employee_id = @teacher OR EXISTS (
                SELECT 1 FROM public.employees e WHERE e.employee_id = @teacher AND (
                    e.job_title ILIKE 'преподаватель'
                    OR EXISTS (SELECT 1 FROM public.instructors i WHERE i.employee_id = e.employee_id)
                    OR EXISTS (SELECT 1 FROM public.exams x WHERE x.employee_id = e.employee_id)
                )
              ))
            """, ct, [..fields, ("oldDate", key.Date), ("oldSubject", key.SubjectCode), ("oldStudent", key.StudentId)]);
    }

    public Task<int> DeleteExam(ExamKey key, CancellationToken ct) => ExecuteAsync("""
        DELETE FROM public.exams WHERE exam_date = @date AND subject_code = @subject AND student_id = @student
        """, ct, ("date", key.Date), ("subject", key.SubjectCode), ("student", key.StudentId));

    private async Task<List<T>> ReadAsync<T>(string sql, Func<NpgsqlDataReader, T> map, CancellationToken ct,
        params (string Name, object? Value)[] parameters)
    {
        await using var command = Command(sql, parameters);
        await using var reader = await command.ExecuteReaderAsync(ct);
        var rows = new List<T>();
        while (await reader.ReadAsync(ct))
            rows.Add(map(reader));
        return rows;
    }

    private async Task<int> ExecuteAsync(string sql, CancellationToken ct, params (string Name, object? Value)[] parameters)
    {
        await using var command = Command(sql, parameters);
        return await command.ExecuteNonQueryAsync(ct);
    }

    private NpgsqlCommand Command(string sql, (string Name, object? Value)[] parameters)
    {
        var command = db.CreateCommand(sql);
        foreach (var (name, value) in parameters)
        {
            if (value is null)
                command.Parameters.AddWithValue(name, NpgsqlDbType.Integer, DBNull.Value);
            else
                command.Parameters.AddWithValue(name, value);
        }
        return command;
    }
}

