# UML diagrams

PlantUML sources for the key aspects of JuryVote. The rendered SVGs sit next to the sources.

| Diagram | Shows |
|---|---|
| [domain.puml](domain.puml) | Domain model: entities, value objects and their relationships (as in `src/JuryVote.Core/Domain.fs` and the DDL in `src/JuryVote.Data/Sql/`) |
| [stage-lifecycle.puml](stage-lifecycle.puml) | Stage status (Planned → Open → Running → Closed) and contest states, with what changes when |
| [architecture.puml](architecture.puml) | Components: controllers, services, stores, the Keycloak policies and the actors |
| [seq-public-voting.puml](seq-public-voting.puml) | Sequence: from contest creation to the first public vote and closing |
| [seq-jury-voting.puml](seq-jury-voting.puml) | Sequence: a jury device joins via QR code, scores and the stage closes |

Re-render after editing a source:

```sh
plantuml -svg docs/diagrams/*.puml -o docs/diagrams
```

(or the VS Code extension *PlantUML*, Ctrl+Shift+B → plantuml)