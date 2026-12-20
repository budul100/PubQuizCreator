# PubQuizCreator

[![Build](https://github.com/budul100/PubQuizCreator/actions/workflows/build.yml/badge.svg)](https://github.com/budul100/PubQuizCreator/actions/workflows/build.yml)
[![License: MIT](https://img.shields.io/github/license/budul100/PubQuizCreator)](LICENSE)
[![.NET](https://img.shields.io/badge/.NET-10.0-512BD4)](https://dotnet.microsoft.com/)

Self-hosted web application to prepare pub quizzes: manage questions, plan rounds and export them as slides, PDF or JSON.

Companion of [PubQuizMaster](https://github.com/budul100/PubQuizMaster), which runs the quiz night itself and reads the JSON export of this app.

## Features

| Area                | Description                                                                                                                                                      |
| ------------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Search              | Search across questions, ideas and quizzes (Ctrl+K), with semantic matches when Ollama is online.                                                                |
| Question Management | Create, edit and categorize questions with attachments (image, audio, video). Tracks usage across quizzes and detects duplicates via vector similarity.          |
| Idea Inbox          | Quick-capture brainstorming ideas (with optional media) before turning them into fully formulated questions.                                                     |
| Contributors        | Invite friends to capture ideas only. Each contributor gets a personal invite link, the author is shown in the idea list.                                        |
| Quiz Planning       | Assemble quizzes from rounds and slots. Round templates, category coverage insights and drag-and-drop ordering.                                                  |
| Multi-format Export | Export selected rounds as PowerPoint decks (`.pptx` or bundled `.zip`), printable overview sheets (`.pdf`) or structured data (`.json`).                         |
| AI Fact-Checking    | One-click clipboard prompt for an external AI review (e.g. Gemini, ChatGPT), based on a customizable prompt template.                                            |

## Technology Stack

| Component  | Technology                                    |
| ---------- | --------------------------------------------- |
| Framework  | ASP.NET Core 10 / Blazor Server               |
| Database   | PostgreSQL 16 with pgvector                   |
| Embeddings | Ollama (`mxbai-embed-large`, 1024 dimensions) |
| Export     | PowerPoint (.pptx), PDF (QuestPDF), JSON      |
| Tests      | xUnit v3 on Microsoft.Testing.Platform        |
| Container  | Docker / Docker Compose                       |
| Registry   | GitHub Container Registry (ghcr.io)           |

## Project Layout

```text
PubQuizCreator.Core       Models, types and interfaces
PubQuizCreator.Data       AppDbContext, EF Core migrations
PubQuizCreator.Services   Data, export, content and Ollama services
PubQuizCreator.Importer   Console tool for bulk import
PubQuizCreator.Web        Blazor Server UI, pages, components, login and invites
PubQuizCreator.Tests      xUnit v3 tests
```

## Deployment

### Prerequisites

- Docker and Docker Compose installed on the host
- An external Docker bridge network named `proxynet` (e.g. for a reverse proxy)
- Ollama reachable from within the container (configured via `Ollama__BaseUrl`), see [OLLAMA.md](OLLAMA.md) for the server setup

### Services

Use [docker-compose.yml](docker-compose.yml) as the template for your server.

| Service              | Description                                                             |
| -------------------- | ----------------------------------------------------------------------- |
| `pubquizcreator-db`  | PostgreSQL 16 with pgvector, internal network only, health-checked      |
| `pubquizcreator-web` | Blazor application, connected to `proxynet` and the internal db network |

Every push to `main` runs the `Build Docker Image` workflow. It builds the `linux/arm64` image, pushes it to `ghcr.io/budul100/pubquizcreator` and deploys it over SSH (see [deploy-standard.md](.github/deploy-standard.md)). The compose file on the server therefore has to reference `ghcr.io/budul100/pubquizcreator:latest`. The `Deploy Docker Image` workflow repeats only the deployment step and is started manually.

### Configuration

Set in `.env`:

| Variable                            | Description                                                                              |
| ----------------------------------- | ---------------------------------------------------------------------------------------- |
| `DB_PASSWORD`                       | PostgreSQL password for the `pubquizcreator` database user                               |
| `Auth__Username` / `Auth__Password` | Cookie authentication credentials for the web interface                                  |
| `Ollama__BaseUrl`                   | Ollama API endpoint (e.g. `http://host.docker.internal:11434`)                           |
| `Ollama__EmbeddingModel`            | Optional. Embedding model name, defaults to `mxbai-embed-large`                          |
| `App__SettingsOverridePath`         | Optional. Location of the runtime settings file, defaults to `settings.override.json` next to the app |

Connection string, media and template paths, the Data Protection key volume and the automatic database migration are set in `docker-compose.yml`, not in `.env`.

### Contributors

Besides the admin login, other people can be invited to capture ideas (and nothing else):

1. Open **Contributors** in the navigation, add a contributor by name and copy the invite link (shown only once).
2. Send the link to the person. Opening it signs them in on that device and leads to the capture page, all other pages stay admin only.
3. *New invite link* replaces the old link, *Delete* ends the access with the next request and keeps the ideas of that person without an author.

Sessions last 30 days after the last visit, the invite link signs in again as long as the contributor exists. Test a link in a private window, as an admin session is not replaced.

### Start

Prepare the working directory (e.g. `/opt/pubquizcreator/`):

```text
├── .env
├── docker-compose.yml
├── media/                  # Uploaded images, audio, and videos
├── templates/              # Uploaded PPTX/POTX presentation templates
└── settings.override.json  # Runtime configuration overrides, create it once with {}
```

Create `settings.override.json` before the first start. If the file does not exist, Docker creates a directory with that name and the settings cannot be saved:

```bash
echo '{}' > settings.override.json
```

Start the containers:

```bash
docker compose pull
docker compose up -d
```

## PowerPoint Template

Presentations are generated from `.pptx` or `.potx` templates uploaded in **Settings**. The export clones and fills slides based on predefined slide and shape names. The names can be changed in **Settings** under *Template Placeholders*, an empty field uses the default.

### Slide Names

The template should contain slides named via the `name` attribute in the presentation XML (`p:cSld`):

| Slide Name | Purpose                                                           |
| ---------- | ----------------------------------------------------------------- |
| `Question` | Default slide for regular text questions                          |
| `Media`    | Slide for questions containing image, audio, or video attachments |
| `Answer`   | Optional answer template slide                                    |

*Note: Template slides are cloned for each question slot and automatically removed from the exported presentation.*

#### Setting Slide Names in PowerPoint (VBA)

Use the VBA editor (`Alt + F11`) in PowerPoint to assign names to the template slides:

```vba
Sub RenameCurrentSlide()
    Dim sld As Slide
    Set sld = ActiveWindow.View.Slide
    Dim newName As String
    newName = InputBox("Enter slide name (e.g. Question, Media):", "Rename Slide", sld.Name)
    If newName <> "" Then sld.Name = newName
End Sub
```

To verify a slide name in the Immediate Window (`Ctrl + G`):

```vba
? ActivePresentation.Slides(1).Name
```

### Shape Names

Shape names are **case-sensitive**. Rename shapes using PowerPoint's **Selection Pane** (*Home > Editing > Select > Selection Pane*):

| Shape Name            | Target Content                                                  |
| --------------------- | --------------------------------------------------------------- |
| `Title`               | Slide title (e.g., question number formatted via `TitleFormat`) |
| `Question`            | Short question text                                             |
| `QuestionDescription` | Extended description / notes                                    |
| `Answer`              | Answer text                                                     |
| `AnswerDescription`   | Optional answer notes, left empty if the question has none      |
| `Media`               | Picture/media placeholder for attached image, audio, or video   |

The question and answer notes are also written to the speaker notes of each slide.

## Build and Test

Prerequisites: .NET 10 SDK (version pinned in `global.json`) and Docker Desktop.

Start the local database and Ollama with the helper script. It creates the `ollama_models` volume on first use, waits for both services and pulls the embedding model:

```bat
_Start-Dev.bat
```

- **PostgreSQL:** Port `5433` (database and user `pubquizcreator`, password `dev`)
- **Ollama:** Port `11435`

To do the same by hand:

```bash
docker volume create ollama_models
docker compose -f docker-compose.dev.yml up -d
docker compose -f docker-compose.dev.yml exec ollama ollama pull mxbai-embed-large
```

Launch the web app from your IDE or via CLI:

```bash
dotnet run --project PubQuizCreator.Web --launch-profile "PubQuizCreator (local)"
```

Run the tests:

```bash
dotnet test
```

## License

This project is licensed under the [MIT License](LICENSE).
