# Разработка TempDesk

**Русский** · [English](CONTRIBUTING.en.md)

TempDesk — приложение для Windows 10/11 x64 на C# и WPF. Код проекта распространяется по [лицензии MIT](LICENSE).

## Подготовка

Установите Git и [SDK .NET 10 x64](https://dotnet.microsoft.com/download/dotnet/10.0) с инструментами сборки WPF. Для Visual Studio выберите разработку классических приложений .NET. Поддерживается работа из PowerShell. Версию SDK задаёт `global.json`. Простого установочного пакета Runtime для компиляции недостаточно.

```powershell
git clone https://github.com/ledneev/TempDesk.git
Set-Location TempDesk
git switch -c feature/short-description
dotnet restore TempDesk.sln --locked-mode
dotnet build TempDesk.sln -c Debug --no-restore
dotnet run --project TempDesk\TempDesk.csproj --no-build
```

Для отладки в IDE откройте `TempDesk.sln`, назначьте `TempDesk` запускаемым проектом и запустите отладку. Завершите ранее запущенный экземпляр через меню трея. Повторный запуск активирует существующее окно.

## Изменения

- Следуйте `.editorconfig`. Ограничивайте размер коммита одной задачей. В сообщении укажите назначение изменения, например `fix: retain pending records when a file is locked`.
- При изменении документации обновляйте обе версии. Рядом с русским файлом лежит английский с суффиксом `.en`, например `README.md` и `README.en.md`.
- Зависимости устанавливаются восстановлением NuGet. После намеренного изменения PackageReference выполните `dotnet restore TempDesk.sln --force-evaluate` и проверьте оба `packages.lock.json`. Обновите уведомления в `docs/third-party`.
- Для интерфейса используйте текущие стили, динамические кисти и русские ключи ресурсов. Проверьте минимальный размер окна, светлую и тёмную темы, масштабирование экрана и работу с клавиатуры.
- Для изменений в хранилище сначала напишите регрессионный тест с отдельной временной директорией. Используйте синтетические файлы. Сохраняйте принципы [безопасной очистки](ARCHITECTURE.md).
- Не включайте в коммиты личные пути, реальные данные буфера, журналы, ключи подписи, настройки разработчика и результаты сборки.

## Проверки перед pull request

```powershell
dotnet restore TempDesk.sln --locked-mode
dotnet build TempDesk.sln -c Release --no-restore -warnaserror
dotnet test TempDesk.sln -c Release --no-build
dotnet list TempDesk.sln package --vulnerable --include-transitive
git diff --check
```

Для отдельного теста используйте `dotnet test --filter FullyQualifiedName~ExcelTests`. При локальном запуске тест записи в системный буфер пропускается. Не подменяйте переменные окружения GitHub Actions для его принудительного запуска. На одноразовом Windows runner проверяется настоящий буфер, в остальных сценариях используйте внедрённый снимок.

Передайте в PR краткое описание, риски, результаты автоматических тестов и [ручного чек-листа](docs/MANUAL-TESTING.md). Для UI приложите скриншоты с обезличенными примерами. Windows CI запускается при push и pull request в `main`. Не используйте force push в общую ветку.

## Публикация

1. Обновите `Version` в `TempDesk/TempDesk.csproj`, версию в `TempDesk/app.manifest`, историю изменений, ссылки и обе памятки (`PORTABLE.txt` и `PORTABLE.en.txt`). Проверьте CI для конкретного коммита.
2. Выполните `.\scripts\Publish-Portable.ps1` в PowerShell. При повторной сборке используйте новую папку через `-OutputDirectory`. Публикация не использует обрезку сборок.
3. Распакуйте ZIP в новую папку и проверьте запуск `TempDesk.exe`, создание файлов, предупреждение при выходе и очередь очистки. Сравните SHA-256.
4. Создавайте тег и релиз только для проверенного коммита и с разрешения владельца. Прикрепите ZIP и контрольную сумму. Опишите известные ограничения и фактически проверенные среды.

Команды сборки без упаковки и запуск portable-версии приведены в [README](README.md).
