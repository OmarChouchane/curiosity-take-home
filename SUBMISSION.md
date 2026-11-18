# What to send back

One git bundle of this repository, with all branches:

```bash
git bundle create boreal-<your-name>.bundle --all
```

Check it before you send it:

```bash
git bundle verify boreal-<your-name>.bundle
```

The bundle must contain:

- your work, committed. If you did not use git as you went, one commit at the end is enough.
- what you built for the engineer at the desk and the dashboard for the support lead. Commit the code
  and the workspace definitions (the Curiosity CLI exports custom endpoints, indexes and other
  definitions as a folder; see
  [export workspace definitions](https://docs.curiosity.ai/cli/export-workspace-definitions)).
- optional: `ai-logs/`, the raw export of your AI sessions (see "Git and AI logs" in `README.md`).

Do not send:

- slides. You present live in the call;
- tokens or passwords. Check `ai-logs/` for them before you make the bundle.

The data files are already in the repository. Leave them there and do not change them.
