# The Method screen

[Design pages](index.md) · [Help home](../index.md) · [The method screen in use](../method-screen.md)

The Method feature reads the method kit from disk and shows it, read-only, as pages: the rules and why, each pipeline
drawn with its gates, the project format, the writing skills, the hooks, and what Theseus enforces for itself. It never
writes the method. When a file in the method folder changes while the window is open, the pages are read again.

## Scenarios

| # | Scenario | Diagram |
|---|---|---|
| M1 | The user opens the Method window and the method is read | [M1](#m1-the-user-opens-the-method-window) |
| M2 | No method folder is set and no plugin is installed | [M2](#m2-no-method-folder-is-known) |
| M3 | A method file changes while the window is open | [M3](#m3-a-method-file-changes-while-the-window-is-open) |
| M4 | A method file does not read | [M4](#m4-a-method-file-does-not-read) |
| M5 | The folder cannot be read at all | [M5](#m5-the-folder-cannot-be-read) |
| M6 | The user chooses another method folder | [M6](#m6-the-user-chooses-another-method-folder) |
| M7 | The user follows a link on a page | [M7](#m7-the-user-follows-a-link-on-a-page) |

## Where it sits in the layers

```mermaid
flowchart TB
  subgraph App["Theseus.App"]
    MW["MethodWindow"]
    MD["MethodDesktop : IMethodDesktop"]
    MM["MethodModule (composition)"]
  end
  subgraph VM["Theseus.ViewModels"]
    MVM["MethodViewModel"]
    MPV["MethodPartViewModel"]
    IMD["IMethodDesktop (port)"]
  end
  subgraph Model["Theseus.Model / Method"]
    MF["MethodFolder"]
    MR["MethodReading"]
    MB["MethodBook"]
    MP["MethodPages"]
    IMF["IMethodFiles (port)"]
    IME["IMethodFolderEvents (port)"]
  end
  subgraph Infra["Theseus.Infrastructure / Persistence / Method"]
    MFF["MethodFolderFiles : IMethodFiles"]
    MFW["MethodFolderWatcher : IMethodFolderEvents"]
  end
  MM --> MVM
  MW --> MVM
  MVM --> MF
  MVM --> MR
  MVM --> MP
  MVM --> IMD
  MD -.implements.-> IMD
  MR --> IMF
  MVM --> IME
  MFF -.implements.-> IMF
  MFW -.implements.-> IME
```

The model reads and shapes the method; it touches the disk only through two ports, `IMethodFiles` for reading the
folder and `IMethodFolderEvents` for hearing that it changed. Infrastructure implements both. The view model knows
nothing of WPF: opening a file and choosing a folder go through `IMethodDesktop`, which the App implements.

## The object model

```mermaid
classDiagram
  class MethodViewModel {
    +Parts : ObservableCollection~MethodPartViewModel~
    +Selected : MethodPartViewModel
    +IsOpen : bool
    +IsReading : bool
    +FolderText : string
    +OpenCommand
    +RefreshCommand
    +ChooseFolderCommand
    +OpenInEditorCommand
    +Follow(Uri) bool
  }
  class MethodFolder {
    +Find() MethodLocation
  }
  class MethodLocation {
    +Folder : string
    +IsInstalledCopy : bool
  }
  class MethodReading {
    +Read(folder) MethodBook
  }
  class MethodBook {
    +Version : string
    +RuleGroups
    +Pipelines
    +Skills
    +Hooks
    +Files
    +Problems
  }
  class MethodPages {
    +Of(MethodBook) IReadOnlyList~MethodPage~
  }
  class MethodPage {
    +Id : string
    +Title : string
    +Markdown : string
    +Source : MethodFile
  }
  class MethodPartViewModel
  class IMethodFiles {
    <<interface>>
    +Read(folder) IReadOnlyList~MethodFile~
  }
  class IMethodFolderEvents {
    <<interface>>
    +Watch(folder)
    +Changed
  }
  class IMethodDesktop {
    <<interface>>
    +Open(path)
    +ChooseFolder(title, current) string
  }
  MethodViewModel --> MethodFolder : finds the folder
  MethodViewModel --> MethodReading : reads it
  MethodViewModel --> MethodPages : turns it into pages
  MethodViewModel --> IMethodFolderEvents : hears changes
  MethodViewModel --> IMethodDesktop : opens files, asks for a folder
  MethodViewModel "1" *-- "*" MethodPartViewModel : Parts
  MethodPartViewModel --> MethodPage
  MethodFolder ..> MethodLocation : returns
  MethodReading --> IMethodFiles
  MethodReading ..> MethodBook : builds
  MethodPages ..> MethodPage : builds
```

```mermaid
classDiagram
  class MethodReading
  class ReadmeRules
  class WhyRules
  class PipelineReading
  class YamlSubset
  class WritingSkillReading
  class MethodHooks
  class MethodProblem {
    +Path : string
    +Line : int
    +Message : string
  }
  class MethodPages
  class RulePages
  class PipelinePages
  class ReferencePages
  class MethodDiagrams
  class TheseusEnforcement
  class MethodLinks
  MethodReading --> ReadmeRules : README rules
  MethodReading --> WhyRules : rule files
  MethodReading --> PipelineReading : pipelines/*.yaml
  PipelineReading --> YamlSubset
  MethodReading --> WritingSkillReading : skills/*/SKILL.md
  MethodReading --> MethodHooks : hooks.json
  MethodReading ..> MethodProblem : a file that does not read
  MethodPages --> RulePages
  MethodPages --> PipelinePages
  MethodPages --> ReferencePages
  MethodPages --> MethodDiagrams
  MethodPages --> MethodLinks : rewrites links between files to pages
  PipelinePages --> MethodDiagrams : a drawn pipeline
  MethodDiagrams --> TheseusEnforcement : marks what Theseus enforces
```

Reading is split by file kind, so each reader knows one format. A file that does not read becomes a `MethodProblem`
on the book rather than an error: every other part still shows, and the page for the broken file says what is wrong
and on which line.

## States

```mermaid
stateDiagram-v2
  [*] --> Closed
  Closed --> Reading : Open
  Reading --> Shown : read off the window's thread, pages built
  Reading --> NoFolder : no folder setting and no plugin
  Reading --> Failed : the folder cannot be read
  Shown --> Reading : a file changes, F5, or another folder is chosen
  Failed --> Reading : F5
  NoFolder --> Reading : a folder is chosen
  Shown --> Closed : Close
  Failed --> Closed : Close
  NoFolder --> Closed : Close
```

## The scenarios step by step

### M1 The user opens the Method window

```mermaid
sequenceDiagram
  actor User
  participant MW as MethodModule / MethodWindow
  participant VM as MethodViewModel
  participant MF as MethodFolder
  participant EV as IMethodFolderEvents
  participant MR as MethodReading
  participant FS as IMethodFiles
  participant MP as MethodPages
  User->>MW: File › Method… (Ctrl+Shift+M)
  MW->>VM: OpenCommand
  VM->>VM: IsOpen = true
  VM->>MF: Find()
  MF-->>VM: MethodLocation (setting, else the plugin's folder)
  VM->>EV: Watch(folder)
  VM->>VM: IsReading = true
  par off the window's thread
    VM->>MR: Read(folder)
    MR->>FS: Read(folder)
    FS-->>MR: method files
    MR-->>VM: MethodBook
    VM->>MP: Of(book)
    MP-->>VM: pages
  end
  VM->>VM: Show: Parts filled, the page shown before is kept
  MW-->>User: the parts list and the selected page
```

### M2 No method folder is known

```mermaid
sequenceDiagram
  actor User
  participant VM as MethodViewModel
  participant MF as MethodFolder
  User->>VM: Open
  VM->>MF: Find()
  MF-->>VM: null (no setting, plugin not installed)
  VM->>VM: ShowNoFolder: Parts cleared
  VM-->>User: "Theseus does not know where your method is. Choose the folder…"
```

### M3 A method file changes while the window is open

```mermaid
sequenceDiagram
  participant Disk as method folder
  participant W as MethodFolderWatcher
  participant VM as MethodViewModel
  participant MR as MethodReading
  Disk->>W: file changed
  W->>W: wait until changes stop (400 ms)
  W-->>VM: Changed
  VM->>VM: posted to the window's thread
  alt window open
    VM->>MR: Read(folder), off the window's thread
    MR-->>VM: MethodBook
    VM->>VM: Show, unless a newer read has started
  else window closed
    VM->>VM: nothing
  end
```

A read numbers itself; when it finishes, it shows its result only if no newer read began meanwhile, so a burst of
changes never shows an older reading over a newer one.

### M4 A method file does not read

```mermaid
sequenceDiagram
  participant MR as MethodReading
  participant PR as PipelineReading
  participant VM as MethodViewModel
  actor User
  MR->>PR: Read(pipelines/feature.yaml)
  PR-->>MR: MethodFormatException(line 12)
  MR->>MR: Problems += MethodProblem(path, 12, message)
  MR-->>VM: MethodBook with the other parts
  VM-->>User: every other page shows, and the broken file's page says what is wrong and where
```

### M5 The folder cannot be read

```mermaid
sequenceDiagram
  participant VM as MethodViewModel
  participant MR as MethodReading
  actor User
  VM->>MR: Read(folder), off the window's thread
  MR-->>VM: IOException or UnauthorizedAccessException
  VM->>VM: Fail: keeps the location, IsReading = false
  VM-->>User: "It could not be read: … Press F5 to read it again."
```

### M6 The user chooses another method folder

```mermaid
sequenceDiagram
  actor User
  participant VM as MethodViewModel
  participant D as IMethodDesktop
  participant S as settings
  User->>VM: Choose folder…
  VM->>D: ChooseFolder(title, current)
  D-->>VM: folder, or null when cancelled
  alt a folder was chosen
    VM->>S: save Method folder
    VM->>VM: Read(): watch the new folder, read it, show it
  else cancelled
    VM->>VM: nothing changes
  end
```

### M7 The user follows a link on a page

```mermaid
sequenceDiagram
  actor User
  participant MW as MethodWindow
  participant VM as MethodViewModel
  participant D as IMethodDesktop
  User->>MW: clicks a link
  MW->>VM: Follow(address)
  alt a link to another part of the method
    VM->>VM: Selected = that part
  else a link to a method file
    VM->>D: Open(full path)
  else any other address
    VM-->>MW: false: the window opens it in the browser
  end
```

`MethodLinks` rewrites links between method files into links between pages when the pages are built, so a link in
the README to a pipeline file opens that pipeline's page.
