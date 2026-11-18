# Glossary

Boreal Wind Systems is fictional, and so is every operator, site, part and person in the data.

| Term | Meaning | Looks like |
|---|---|---|
| Turbine | One wind turbine in the fleet. Identified by its serial. | `BW-000123` (padded), `BW123` (bare) or `bw123`; all name the same turbine |
| Model | The turbine type. Six models in three families (B3, B4, B6). | `B4-150` |
| Operator | The company that runs the wind farm and opens the cases. | `Sorrel Wind Holdings` |
| Site | A wind farm. Belongs to one operator; holds several turbines. | `Harrow Fell` |
| Chapter | Two-digit code for a turbine system, the top level of the technical breakdown. | `21` Gearbox, `24` Pitch system, `28` Control system |
| Section | Four-digit code for a sub-system inside a chapter. Parts, fault codes and bulletins belong to a section. A case is filed under the section the operator picked when opening it, which is not always where the issue belongs. | `21-10` Lubrication (also written `2110` or `CH 21-10` by some systems) |
| Part number | A replaceable component. | `GB-3795-G`; other systems write `GB3795G` or `GB 3795 G` |
| Fault code | A code the turbine's controller raises. Belongs to a section; its description says what tripped. | `E-2104` |
| Service bulletin | A document from Boreal telling operators to inspect or modify something on some models, often replacing one part with another. | `SB-21-001` |
| Case | A support case opened by an operator about one turbine. Has a title, a status, a priority, a filed section, fault codes, sometimes a bulletin, and a conversation. | `CS-2024-00123` |
| Message | One turn of the case conversation, by the operator or by Boreal support. | free text, multi-line |
| Status | Open, Pending customer, Resolved, Closed. | |
| Priority | P1 (most urgent) to P4 (least urgent), as set by the operator. | |
| Reported part / replaced part | On some cases, the parts the operator reported or Boreal replaced, as structured rows. On the others, the parts appear only in the messages. | |
| Similar cases | Two cases an engineer would treat as the same underlying issue: same root cause, so the diagnosis of one applies to the other. Not merely the same model, chapter or operator. | |
