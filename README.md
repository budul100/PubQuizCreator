# PubQuizCreator

[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](LICENSE)

Self-hosted quiz management and export application.

PubQuizCreator is a self-hosted web application for managing pub quiz questions, rounds, and templates, and for exporting completed quizzes as PowerPoint presentations, PDF documents, or JSON data. It uses PostgreSQL with the pgvector extension to store questions and to find similar ones via Ollama embeddings.

## Technology Stack

| Component  | Technology                                    |
| ---------- | --------------------------------------------- |
| Framework  | ASP.NET Core 10 / Blazor Server               |
| Database   | PostgreSQL 16 with pgvector                   |
| Embeddings | Ollama (`mxbai-embed-large`, 1024 dimensions) |
| Export     | PowerPoint (.pptx), PDF (QuestPDF), JSON      |
| Container  | Docker / Docker Compose                       |
| Registry   | GitHub Container Registry (ghcr.io)           |

---

## Deployment

### Prerequisites

- Docker and Docker Compose installed on the host
- An external Docker bridge network named `proxynet` (e.g. for a reverse proxy)
- Ollama reachable from within the container (configured via `Ollama__BaseUrl`), see [OLLAMA.md](OLLAMA.md) for the server setup

### Services (`docker-compose.yml`)

| Service       | Description                                                       |
| ------------- | ----------------------------------------------------------------- |
| `pubquiz-db`  | PostgreSQL 16 with pgvector, internal network only, health-checked |
| `pubquiz-web` | Blazor application, connected to `proxynet` and the internal db network |

Use [docker-compose.yml](docker-compose.yml) as the template for your server.

Every push to `main` runs the `Build Docker Image` workflow. It builds the `linux/arm64` image, pushes it to `ghcr.io/budul100/pubquizcreator` and deploys it over SSH (`docker compose pull` and `docker compose up -d --no-build` in `/opt/pubquizcreator`). The compose file on the server therefore has to reference `ghcr.io/budul100/pubquizcreator:latest`. The `Deploy Docker Image` workflow repeats only the deployment step and is started manually.

### Environment Variables (`.env`)

| Variable                            | Description                                                                     |
| ----------------------------------- | ------------------------------------------------------------------------------- |
| `DB_PASSWORD`                       | PostgreSQL password for the `pubquiz` database user                             |
| `ConnectionStrings__Default`        | Full Npgsql connection string                                                   |
| `Auth__Username` / `Auth__Password` | Cookie authentication credentials for the web interface                         |
| `Media__StoragePath`                | Absolute path to the media folder inside the container (e.g. `/data/media`)     |
| `Export__TemplatesPath`             | Absolute path to the PPTX templates folder (e.g. `/data/templates`)             |
| `Ollama__BaseUrl`                   | Ollama API endpoint (e.g. `http://host.docker.internal:11434`)                  |
| `Ollama__EmbeddingModel`            | Optional. Embedding model name, defaults to `mxbai-embed-large`                 |
| `App__SettingsOverridePath`         | Optional. Location of the runtime settings file, defaults to `settings.override.json` next to the app |
| `DataProtection__KeysPath`          | Optional. Folder for the Data Protection keys (e.g. `/data/keys`). Without it, every deployment signs all users out |

### Directory Setup

Prepare the working directory (e.g. `/opt/pubquizcreator/`):

```text
├── .env
├── docker-compose.yml
├── keys/                   # Optional: Data Protection keys, mounted to /data/keys
├── media/                  # Uploaded images, audio, and videos
├── templates/              # Uploaded PPTX/POTX presentation templates
└── settings.override.json  # Runtime configuration overrides, create it once with {}
```

Create `settings.override.json` before the first start. If the file does not exist, Docker creates a directory with that name and the settings cannot be saved:

```bash
echo '{}' > settings.override.json
```

To keep logins across deployments, set `DataProtection__KeysPath=/data/keys` in the `environment` section of the `pubquiz-web` service and add the volume `./keys:/data/keys`.

Start the containers:

```bash
docker compose pull
docker compose up -d
```

---

## Features

| Area                | Description                                                                                                                                                  |
| ------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| **Search**          | Search across questions, ideas and quizzes (Ctrl+K), with semantic matches when Ollama is online.                                                            |
| Question Management | Create, edit, and categorize questions with attachments (image, audio, video). Tracks usage history across quizzes and performs vector-based duplicate detection. |
| Idea Inbox          | Quick-capture brainstorming ideas (with optional media) before converting them into fully formulated quiz questions.                                          |
| Quiz Planning       | Assemble quizzes by rounds and slots. Support for round templates, category coverage insights, and drag-and-drop ordering.                                    |
| Multi-format Export | Export selected rounds into styled PowerPoint decks (`.pptx` or bundled `.zip`), printable overview sheets (`.pdf`), or structured data (`.json`).            |
| AI Fact-Checking    | One-click clipboard prompt compilation for external AI review (e.g. Gemini, ChatGPT) using customizable prompt templates.                                     |

---

## PowerPoint Template Setup

Presentations are generated from `.pptx` or `.potx` templates uploaded in **Settings**. The export service clones and populates slides based on predefined slide and shape names.

### Slide Names

The template should contain slides named via the `name` attribute in the presentation XML (`p:cSld`):

| Slide Name | Purpose                                                    |
| ---------- | ---------------------------------------------------------- |
| `Question` | Default slide for regular text questions                   |
| `Media`    | Slide for questions containing image, audio, or video attachments |
| `Answer`   | Optional answer template slide                             |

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

### Required Shape Names

Shape names are **case-sensitive**. Rename shapes using PowerPoint's **Selection Pane** (*Home > Editing > Select > Selection Pane*):

| Shape Name            | Target Content                                                        |
| --------------------- | --------------------------------------------------------------------- |
| `Title`               | Slide title (e.g., question number formatted via `TitleFormat`)       |
| `Question`            | Short question text                                                   |
| `QuestionDescription` | Extended description / notes                                          |
| `Answer`              | Answer text                                                           |
| `Media`               | Picture/media placeholder for attached image, audio, or video         |

---

## Build and Test

Prerequisites: .NET 10 SDK (version pinned in `global.json`) and Docker Desktop.

Start the local database and Ollama with the helper script. It creates the `ollama_models` volume on first use, waits for both services and pulls the embedding model:

```bat
_Start-Dev.bat
```

- **PostgreSQL:** Port `5433` (User and password: `pubquiz`)
- **Ollama:** Port `11435`

To do the same by hand:

```bash
docker volume create ollama_models
docker compose -f docker-compose.dev.yml up -d
docker compose -f docker-compose.dev.yml exec ollama ollama pull mxbai-embed-large
```

Launch the web app directly from your IDE or via CLI:

```bash
dotnet run --project PubQuizCreator.Web --launch-profile "PubQuizCreator (local)"
```

Run the tests (xUnit v3 on Microsoft.Testing.Platform):

```bash
dotnet test
```

---

## License

This project is licensed under the [MIT License](LICENSE).
