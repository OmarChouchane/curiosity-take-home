# Connector

Loads a Boreal export into the workspace graph. `Boreal.Connector <export folder> [--mode full|data|delta] [--dry-run] [--report <file>]`.

| Mode | Does |
|---|---|
| `data` | loads `<export>/data` as delivered |
| `delta` | applies `<export>/delta` on top of a workspace loaded with `data` |
| `full` (default) | data + delta in one run |
| `--dry-run` | reads and checks the export, prints the data-quality report, writes nothing (no token needed) |
| `--snapshot <file>` | dumps every case with its properties and edges, sorted, to compare two workspaces |


## Pipeline

```mermaid
flowchart LR
  CSV[11 CSV files + delta] --> N[Normalise keys] --> M[Merge S1/S2<br/>apply delta<br/>stub orphans<br/>drop withdrawn]
  M --> T[Read conversation:<br/>part mentions, bulletins,<br/>inferred section,<br/>similarity text]
  T --> W[Write graph<br/>unique keys, unique links,<br/>remove stale edges]
```

All of it except the last box is pure code over files (`ExportLoader`, `TextAnalysis`, `Normalise`, `Csv`); it runs without a workspace (`--dry-run`).

## Data inconsistencies and policies

Counts from `--dry-run` on this export (`--report` writes them as JSON, with examples).

| Inconsistency | Count | Policy |
|---|---|---|
| Turbine written `BW-000123`, `BW123`, `bw123` | all 1,600 case rows | normalised to `BW-000123` |
| Section written `21-10`, `2110`, `CH 21-10` | all S2 rows, 40 bulletins | normalised to `21-10` |
| Part number written `GB-3795-G`, `GB3795G`, `GB 3795 G` | case_parts and all messages | normalised to `GB-3795-G`; only catalogue parts are linked, others reported (0 here) |
| Dates ISO in S1, `dd/MM/yyyy` in S2 and delta | all rows | both parsed to UTC dates; day-first is certain (values such as `19/11/2023`) |
| Fault codes in lower case, `;` and `; ` separators | 129 rows | upper case, split, de-duplicated, order kept (first = primary) |
| Case in both S1 and S2 | 40 | **S2 wins as a whole row** (current tool, later state). Only `status` and `closed` differ; every difference is reported. Empty S2 fields are not filled from S1. |
| Messages whose case is in no case file (2022 conversations) | 138 cases | **stub case**: one node per conversation, `Source = Stub`. Title, turbine and primary code read from the text. They are ranked like other cases (decision: an engineer may want an old diagnosis even without the ticket row). |
| Case turbine not in `turbines.csv` (`BW615`, `BW746`, ...) | 15 | case kept, turbine id kept on the case, no turbine edge (would create a turbine with no model or site) |
| Filed section is not where the issue is | 119 (by inference) | both kept: `FiledUnder` (operator choice) and `InferredSection` (diagnosed part, else primary fault code) |
| Same turbine and same title on two cases | 39 pairs | kept; reported. They are opened months apart: recurrences, not duplicates. Only the source decides what is withdrawn. |
| Withdrawn cases (duplicate, test, opened in error) | 25 | deleted with their messages: no signal can reach them |
| Delta changes `status`, `closed` and `section` of existing cases | 60 / 60 / 4 | the delta row replaces the case row; stale edges (old section) removed |
| "A second code E-xxxx is also in the alarm list" | 483 sentences in `data/messages.csv` | that code stays on the case but is not primary and the sentence is not in the similarity text |
| Bulletin introduces a part that replaces another | 22 new parts | `Supersedes` edge between the parts. **Not** merged into one key: one bulletin replaces the drive-end and the non-drive-end bearing with one new part. |
| Structured `case_parts` mix the failed part with parts checked on the side | 722 cases | loaded as `ReportedPart` / `ReplacedPart`; measured as a signal and dropped |

Not loaded: nothing is left out. `sites.csv` operators agree with `turbines.csv` (checked, 0 conflicts).

## Graph model

```mermaid
flowchart LR
  Case -- DiagnosedPart / ListedPart / IncidentalPart --> Part
  Case -- ReportedPart / ReplacedPart --> Part
  Case -- PrimaryFaultCode / HasFaultCode --> FaultCode
  Case -- RefersToBulletin --> Bulletin
  Case -- FiledUnder / InferredSection --> Section
  Case -- ForTurbine --> Turbine
  Case -- HasMessage --> Message
  Part -- Supersedes --> Part
  Part -- InSection --> Section
  FaultCode -- InSection --> Section
  Bulletin -- BulletinReplaces / BulletinIntroduces --> Part
  Section -- InChapter --> Chapter
  Turbine -- OfModel --> Model
  Turbine -- AtSite --> Site
  Site -- OperatedBy --> Operator
```

Every edge is written in both directions (`DiagnosedPart`/`DiagnosedIn`, ...).

Part mentions are classified per sentence of the conversation (`TextAnalysis.Classify`):

| Kind | Example | Edge |
|---|---|---|
| Diagnosis | "This is a planet carrier bearing GB-5087-C failure." | `DiagnosedPart` |
| Part list | "Reference part number(s): GB 5087 C, GB 6596 D." | `ListedPart` |
| Incidental | "While on site we also checked the spacer sleeve (GB-8869-C); no findings." | `IncidentalPart` |

Parts named only by their catalogue description ("the planet carrier bearing") are found too. A part keeps its strongest kind.

## Re-runs and the delta

- Every node has a natural key; every link is unique. A second run creates nothing new (checked: snapshot of a second full run is identical, 0 edges removed).
- For a case that already exists, the connector reads its current edges and removes those the new state does not have.
- `--mode delta` recomputes the state with and without the delta and writes every case whose result changed, not only the cases the delta names: boilerplate detection is corpus-wide, so new messages can change other cases' similarity text. This run: 89 cases changed, 86 named by the delta.
- **Checked:** workspace A loaded with `data` then `delta`, workspace B loaded with `full`: `--snapshot` of both is byte-identical (1,613 cases, all properties and edges).

## Known limits

- The sentence patterns (incidental, part list, "second code") describe how this support desk writes. They are the most export-sensitive code. On an export from another desk they would need review.
- The boilerplate rule (a sentence fingerprint seen in three or more chapters is boilerplate) needs a few hundred cases to work.
- Packages are at their latest stable versions (`Curiosity.Library` 26.11.8129, `MessagePack` pinned to 3.1.12); `dotnet list package --vulnerable --include-transitive` reports none. CSV is read with `CsvHelper` 33.1 (34 changed its API).
