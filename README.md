# TwoAgentChat

Minimal C# solution that exposes a two-agent chat workflow over ASP.NET Core.

## What it does

- Creates a teacher agent and student agent on top of the same local Docker-hosted chat model.
- Runs them in a looped workflow.
- Returns the full transcript and the last student reply from `POST /chat`.

## Configuration

Set these values in `src/TwoAgentChat.Api/appsettings.Development.json` or with environment variables:

- `LocalModel__Endpoint`
- `LocalModel__ModelId`
- `LocalModel__ApiKey`

The local model server must expose an OpenAI-compatible chat API from Docker, for example `http://localhost:8000/v1`.
Many local runtimes ignore the API key, but the OpenAI client still expects one, so `local-dev-key` is used by default.

## Run

```powershell
dotnet build TwoAgentChat.sln
dotnet run --project src/TwoAgentChat.Api/TwoAgentChat.Api.csproj
```

## React UI

The workspace now includes a React + Vite frontend in `src/TwoAgentChat.Web`.

Run it in a second terminal:

```powershell
cd src/TwoAgentChat.Web
npm install
npm run dev
```

- UI URL: `http://localhost:5173`
- The frontend forwards `POST /chat` to `http://localhost:5158/chat` via Vite proxy.

## Example request

```http
POST /chat
Content-Type: application/json

{
  "message": "Help me understand recursion with a simple example.",
  "maxTurns": 3
}
```

## Docker model notes

- Start your model container so it exposes an OpenAI-compatible endpoint.
- Update `LocalModel:Endpoint` and `LocalModel:ModelId` to match that container.
- Then run the API and call `POST /chat`.

## Package notes

- `Microsoft.Agents.AI.Workflows` `1.6.1`
- `Microsoft.Extensions.AI.OpenAI` `10.4.0`
- `OpenAI` `2.9.1`

If you update package versions, rebuild and re-verify the workflow API surface because these previews change frequently.

## extra notes run with chat

How to run now:

Terminal 1:
dotnet run --project TwoAgentChat.Api.csproj
Terminal 2:
cd TwoAgentChat.Web
npm run dev
Open:
http://localhost:5173
