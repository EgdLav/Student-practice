# Учебный журнал УП321

Выполнил Лавриненко Егор Дмитриевич.

Настольное приложение на Avalonia и .NET 10. Up321.Desktop открывает окно журнала, Up321.Server обслуживает локальный API, PostgreSQL 18 хранит данные. В pgAdmin база находится в **Servers → PostgreSQL 18 → Databases → up321**.

## Запуск

Скачайте исходники через [Download ZIP](https://github.com/EgdLav/Student-practice/archive/refs/heads/main.zip) и распакуйте их. Для запуска на новом компьютере сначала восстановите базу по инструкции ниже.

В Visual Studio 2026 откройте `Up321.slnx`, выберите профиль **УП321** рядом с кнопкой запуска и нажмите **F5**. Профиль запускает сервер и окно приложения.

Откройте **Start.cmd** в папке решения или выполните в PowerShell:

```powershell
.\Start.ps1
```

Или запустите сервер и приложение в двух терминалах:

```powershell
dotnet run --project Up321.Server
dotnet run --project Up321.Desktop
```

Демонстрационные логины приложения: **prep** — преподаватель, **zav** — заведующий кафедрой, **admin** — администратор. Пароль для них — **123**. Для входа с правами студента нажмите **Я студент**.

| Роль | Студенты | Экзамены | Дисциплины | Сотрудники |
| --- | --- | --- | --- | --- |
| Студент | Просмотр | Просмотр | Просмотр | — |
| Преподаватель | Просмотр | Просмотр, изменение | Просмотр | — |
| Заведующий кафедрой | Полный доступ | Полный доступ | Просмотр, изменение | Просмотр |
| Администратор | Полный доступ | Полный доступ | Полный доступ | Полный доступ |

Полный доступ включает просмотр, добавление, изменение и удаление. Поиск и фильтры действуют одновременно. Для сортировки нажмите заголовок столбца, повторное нажатие меняет направление. У связанных справочных записей сохраняются внешние ключи PostgreSQL. При удалении записи, которую использует другая таблица, журнал объясняет, почему операция недоступна.

## Подключение на другом компьютере

Требуются .NET 10 SDK и PostgreSQL 18. [backup.backup](backup.backup) содержит схему и данные `up321`, включая учебные учётные записи. В pgAdmin в группе **Servers → PostgreSQL 18** создайте пустую базу `up321`, затем нажмите на неё правой кнопкой и выберите **Restore**. Укажите `backup.backup` в формате **Custom or tar**. В параметрах восстановления включите пропуск владельцев (**Owner**) и привилегий (**Privileges**), чтобы восстановить данные перед настройкой роли на новом сервере.

Под владельцем базы создайте PostgreSQL-роль приложения `up321_desktop`, если она ещё отсутствует, и выдайте ей права:

```sql
CREATE ROLE up321_desktop LOGIN PASSWORD 'up321-local';
GRANT CONNECT ON DATABASE up321 TO up321_desktop;
GRANT USAGE ON SCHEMA public, up321_app TO up321_desktop;
GRANT SELECT, INSERT ON up321_app.users TO up321_desktop;
GRANT SELECT ON public.degree_programs, public.departments, public.instructors TO up321_desktop;
GRANT SELECT, INSERT, UPDATE, DELETE ON public.students, public.exams, public.subjects, public.employees TO up321_desktop;
```

В `Up321.Server` создайте файл `appsettings.Local.json` с параметрами подключения:

```json
{
  "ConnectionStrings": {
    "Up321": "Host=localhost;Port=5432;Database=up321;Username=up321_desktop;Password=up321-local"
  }
}
```

Если роль уже существует, укажите её текущий пароль. Строку подключения также можно задать через `ConnectionStrings__Up321`. После настройки запустите проект через **Start.cmd** или Visual Studio.

Если нужно создать учебные аккаунты в базе без бэкапа, сначала выполните [Bootstrap.sql](Up321.Server/Bootstrap.sql), затем задайте `UP321_DEMO_PASSWORD` и запустите:

```powershell
dotnet run --project Up321.Server -- --seed-demo
```

Повторный запуск этой команды добавляет отсутствующие логины и сохраняет уже заданные пароли. Таблица `up321_app.users` хранит соли и хеши PBKDF2-SHA256.

