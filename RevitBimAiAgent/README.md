# Revit BIM AI Agent

A Revit 2025 add-in with an AI assistant that runs entirely on your own computer. You type plain English
in a pane inside Revit; a local model (through Ollama) chooses the actions, and C# code resolves grids,
coordinates, types and units. Every change is shown as a preview and applied only when you click Apply,
as one undo step. Code questions are answered from your own local index of the building codes, with
citations. All Revit actions are offered by the project's own MCP server, so the pane and any other MCP
client use the same tools. Part of [Troy BIM Tools](../README.md).

**Status:** in progress — project setup done: the add-in loads with an About button, and the Agent Host
builds and runs beside it.

## Design

Two processes, so no AI, MCP or web library ever loads into Revit:

| Project | Runs in | What it holds |
|---------|---------|---------------|
| `RevitBimAiAgent.csproj` | Revit | The pane, the Revit API calls and the named-pipe server |
| `Protocol/` | Both | The messages the two exchange; no packages |
| `AgentHost/` | Its own process | The local model client, the MCP server and the code search; listens on `127.0.0.1` only |

## Build and load

Requires Revit 2025 and the .NET 8 SDK or newer. Close Revit first (it locks the add-in DLL), then:

```
dotnet build
```

The build also copies the Agent Host to `AgentHost\` beside the add-in DLL. A Debug build writes a
manifest to `%APPDATA%\Autodesk\Revit\Addins\2025\` that points at the built DLL; `dotnet clean` removes
it. Start Revit 2025: the add-in is on the **Troy BIM Tools** tab, panel **BIM AI Agent**. Revit asks once
per unsigned add-in whether to load it; choose **Always Load**.

The host alone: `AgentHost\RevitBimAiAgent.AgentHost.exe --version`.

## Offline

Every network call goes to this computer: Ollama at `localhost:11434` and the MCP endpoint on
`127.0.0.1`. Only models you have already installed in Ollama are used; nothing is downloaded.

Building-code text is not part of this repository. You build the search index from your own copies of
the code documents.
