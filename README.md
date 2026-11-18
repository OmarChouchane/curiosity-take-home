# Take-home exercise: cases like this one

You take over a client project that an AI assistant started. You learn the client's data and what
the engine does with it, you make it useful for the people at Boreal, and you explain it to them.
**Three hours at most** (section 6).

## 1. The story

Boreal Wind Systems builds wind turbines and runs a fleet support desk: about 1,500 cases, over 120
turbines of six models. An engineer with a new case wants the past cases with the same issue, where
the diagnosis and fix are already written. Today they search by hand and mostly miss. "Cases like
this one" finds them.

**Similar** means an engineer would reuse the diagnosis of the second case for the first: the same
underlying issue, not only the same model or chapter.

## 2. What you get

This repository already contains a working solution. An AI assistant (Claude Opus) built it in one
attempt, on a live workspace. We checked that it runs; nobody reviewed it beyond that.

| Path | What it is |
|---|---|
| `data/` | Boreal's export: eleven CSV files from three systems. Engineering system: `turbines`, `sites`, `models`, `systems`, `parts`, `fault_codes`, `bulletins`. Ticketing tool retired end of 2023: `cases_S1`. Current tool: `cases_S2`, `case_parts`, `messages`. |
| `delta/` | Changes in the current tool in the three weeks after the export: `cases.csv` (same columns as `cases_S2`), `messages.csv`, `withdrawn_cases.csv`. |
| `connector/` | The assistant's connector: loads `data/` and `delta/` into the workspace as a graph. Its README lists the data problems it found and what it did about each. |
| `endpoints/` | The `similar-cases` engine (`src/engine.cs`): the signals, their weights, how they are combined. |
| `front-end/` | The assistant's view: a case page with its similar cases and the contribution of each signal. |
| `dev-queries.json` | Ten cases, each with up to five cases judged similar. The lists are samples, not complete. |
| `dev-set.json` | 60 pairs judged similar or not. Some are near misses: same section, not the same issue. |
| `GLOSSARY.md` | The domain on one page. Read it first. |
| `SUBMISSION.md` | What you send back. |

## 3. Your tasks

Use the three hours to learn. We do not grade what you build at home on its own: an assistant can
build all of it. The tasks are there to make you work through the data and the engine. In the call
we ask about what you learned, on cases you have not seen, and you change things live. What you know
then is what counts, so do not let the assistant do the learning for you.

1. **Understand the data and the engine.** Run the solution (section 7). Read the data. Find out why
   the engine ranks cases as it does. Be ready to explain why the ranking makes sense, and where it
   does not.
2. **Review the assistant's code.** Read all of it: the connector, the engine and the front-end.
   Be ready to tell us where it should be improved, where it makes a tradeoff, and why.
3. **Improve how the data is shown in the workspace** for an engineer at the support desk. They have
   a new case and want the diagnosis and fix from past cases, fast. What "improve" means is your
   decision.
4. **Build a dashboard in the workspace** for Boreal's support lead.
5. **Prepare a presentation of 10 minutes** for Boreal's support lead and one of their engineers: the
   data and what is wrong in it, how the engine works, where it works and where not, what you built
   for the desk and for the lead, and a next step for Boreal. You give it live in the call. No code
   on screen. Slides are optional and you do not need to send them.

Do all five tasks. If time runs out, make a smaller version and say what you cut.

You may change anything, including the connector and the engine, or start again. If you do, be ready
to say why. You do not need to change the engine: if you think it is right, be ready to say why.

## 4. How we evaluate

We evaluate what you know and how you explain it, in the call. We do not grade the code, the view or
the dashboard on their own.

- The main question is: **does the ranking make sense, and why or why not?** A good answer points to
  the data: the cases, their messages, the parts, the fault codes, the signals that link them.
- We ask where the assistant's code should be improved, which tradeoffs it makes, and why.
- We ask why you built the view and the dashboard as you did: which question each part answers for
  the engineer or the support lead, and what you left out.
- `dev-queries.json` and `dev-set.json` are for you, to check your own understanding of the engine.

## 5. The call

About 60 minutes on the project, then a general conversation:

- your presentation (10 minutes);
- questions about the data and the engine, on cases we choose;
- your review of the assistant's code: where it should be improved, its tradeoffs, and why;
- a live change: a new request from Boreal, on your machine, with your assistant allowed on screen.
  Be ready to say what you expect before you run it;
- your commits and logs, if you sent them, or how you worked, if not.

In the call you talk, not your assistant.

## 6. Rules and time

- **Three hours at most**, after the setup in section 7.
- **Any tool is allowed**, AI assistants included.
- **C#** for anything that runs in the workspace. Anything for your own scripts.
- **Do not publish** the data or your work.
- **Blocked by setup?** If a step fails and you cannot fix it in 20 minutes, write to us. Setup
  problems are not part of the exercise.

## 7. Setup and running the solution

1. **Workspace.** With Docker:

   ```bash
   mkdir -p ~/curiosity/storage
   docker run -d -p 8080:8080 -v ~/curiosity/storage:/data/ -e storage=/data/curiosity curiosityai/curiosity:73634
   ```

   Open http://localhost:8080, log in with `admin` / `admin`, follow the wizard
   ([quickstart](https://docs.curiosity.ai/workspace/getting-started/quickstart)).

2. **Tools.** .NET SDK 11, the Transpose compiler (`dotnet tool install --global Transpose.Compiler`),
   the Curiosity CLI (`dotnet tool install --global Curiosity.CLI`). Keep the package versions in
   this repository.

3. **Token.** In the workspace, create a Library token for the connector (see
   [token scopes](https://docs.curiosity.ai/workspace-api/token-scopes) and
   [developer prerequisites](https://docs.curiosity.ai/workspace/getting-started/developer-prerequisites)).
   Keep it in your environment, never in the repository:

   ```bash
   export CURIOSITY_API_TOKEN=<your library token>
   ```

4. **Load the export.** The repository root is the export folder (it holds `data/` and `delta/`).
   The connector loads `data/`, then applies `delta/` on top:

   ```bash
   dotnet run --project connector/src -c Release -- .
   ```

   `connector/README.md` lists the options, for example `--dry-run`, which checks the export
   without a workspace.

5. **Upload the endpoints and the search indexes.**

   ```bash
   endpoints/build.sh
   curiosity-cli import-workspace-definitions -s http://localhost:8080/ -t "$CURIOSITY_API_TOKEN" --import-path endpoints/definitions -z
   ```

   `endpoints/build.sh` makes the two endpoint files from `endpoints/src/engine.cs`. Run both
   commands again after you change the engine. `build.sh` is a bash script: on Windows, use WSL or
   Git Bash.

   The workspace then computes a text embedding for every case. **This can take up to 30 minutes**
   on a laptop; start it first and read the data meanwhile. Until it is complete, the rankings use
   the graph signals and a partial text index. It is complete when this returns `"ready":true`:

   ```bash
   curl -s -X POST http://localhost:8080/api/endpoints/external/similar-cases/status
   ```

6. **Build and upload the front-end.** Create an Interface Upload token in the workspace (see
   [token scopes](https://docs.curiosity.ai/workspace-api/token-scopes)), then:

   ```bash
   export CURIOSITY_INTERFACE_TOKEN=<your interface upload token>
   dotnet build front-end
   ```

   The build uploads the front-end when the token is set.

7. **Open it.** Go to http://localhost:8080, open a case, and look at its similar cases and the
   contribution of each signal.

## 8. Git and AI logs

Both are optional. We prefer to have them: in the call we use them to ask about how you worked.

- **Git.** Commit as you go. Make small commits with a message that says why. Do not squash.
- **AI logs.** Send the raw export of your sessions from the tool you used, not a summary, in
  `ai-logs/`. In Claude Code, `/export` writes a session to a file, and the full transcripts are in
  `~/.claude/projects/`. Remove tokens and passwords; change nothing else.

## 9. Platform hints

- Docs, in order of use:
  [developer prerequisites](https://docs.curiosity.ai/workspace/getting-started/developer-prerequisites),
  [data connectors](https://docs.curiosity.ai/workspace-data-and-integrations/data-integration/connectors),
  [custom endpoints](https://docs.curiosity.ai/workspace-build/apis-and-customization/extensibility-and-apis/custom-endpoints),
  the [Similarity Engine](https://docs.curiosity.ai/workspace-build/search-and-nlp/similarity-and-vector-search/similarity-engine),
  [vector search](https://docs.curiosity.ai/workspace/core-concepts/search/vector-search) and
  [custom front-ends](https://docs.curiosity.ai/workspace-build/apis-and-customization/custom-front-end/).
  All docs: https://docs.curiosity.ai/workspace/.
- The workspace shell (Manage, Shell) runs `Q()` queries on the graph.
  `return Q().StartAt("Case").EmitNeighborsSummary();` shows the graph after a load.
- A signal is a two-hop walk: seed case, out to the shared thing, out to other cases. The engine adds
  the weighted signals; `SimilarityResult.Scores` holds, for each candidate, the total score and the
  contribution of each signal.
- Text similarity runs on a built-in embedding model on the CPU; no external API is needed.
- Front-end: `SearchArea().WithSimilarityEngine(...)` shows a list of similar cases with the
  contribution of each signal; `front-end/src/CaseRenderer.cs` uses it, with facets and a search box
  whose text re-ranks the list.

## 10. Questions we expect

**Can I modify the data files?** No. Code can clean, normalise and reject.

**Is there an LLM?** Not needed or provided. If you use one, use your own key and keep it out of the
repository.

**The workspace will not start?** Write to us the same day.

**Can I use my assistant in the call?** In the live change, yes. In the rest of the call, only if
necessary. You talk, not your assistant.

**What to send back?** One git bundle of this repository; see `SUBMISSION.md`.
