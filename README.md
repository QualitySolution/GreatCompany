# QS: Великая компания

Настольное приложение для учёта денежных потоков, проектов и рабочего времени.

## Документация

[Руководство пользователя](https://doc.great.qs-it.ru) собирается на Antora. Исходники находятся в [docs](docs). Для локальной сборки нужен Node.js 20 или новее.

```bash
cd docs
npm ci
npm exec -- antora generate --clean antora-playbook.yml
```

Сайт собирается в `docs/build/site`. Jenkins собирает и публикует документацию при каждом запуске из `main`. Каталог публикации на `odysseus.srv.qsolution.ru` — `/var/www/doc-greatcompany/`.

[Правила оформления интерфейса](UI_GUIDELINES.md) предназначены для разработчиков.

## Сборка

```bash
git submodule update --init --recursive
dotnet build GreatCompany.sln
```

Основной проект: `GreatCompany/GreatCompany.csproj`.

Библиотеки QS подключены сабмодулем `QSProjects` с ветки `develop`.
