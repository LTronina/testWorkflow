# TwoAgentChat.Web

React + Vite frontend for the TwoAgentChat API.

## What it does

- Sends user prompts to `POST /chat`.
- Displays the two-agent transcript (teacher/student) and final reply.
- Uses Vite proxy so frontend requests to `/chat` forward to the .NET backend during development.

## Run

1. Start backend API (from repository root):

```powershell
dotnet run --project src/TwoAgentChat.Api/TwoAgentChat.Api.csproj
```

2. Start frontend (from this folder):

```powershell
npm install
npm run dev
```

Frontend runs at `http://localhost:5173` and forwards `/chat` to `http://localhost:5158`.

## Build

```powershell
npm run build
```
