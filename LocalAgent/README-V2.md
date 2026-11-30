# KStruct AutoTest V2 (local, read-only)

Based on Local Agent V1. Revit 2024, pyRevit IronPython 2.7.12.
The original Check Rebar Tags command is unchanged. No changes to KStruct DLL sources.
This is a locally approved job runner, not a remote execution service.

## Install/update
1. Download and extract this branch ZIP. Close Revit.
2. Open Windows PowerShell 5.1 in the extracted LocalAgent folder.
3. Review Install.ps1, then run it. If execution policy blocks it, use a process-scoped RemoteSigned policy and unblock the reviewed scripts if required.
4. Ensure C:\KStructAgent\Extensions is registered in pyRevit custom extension directories.
5. Reopen Revit. KStruct Test > Diagnostics should contain Check Rebar Tags and Run Local Job.

## Run
From the extracted LocalAgent folder run:
```powershell
.\New-TestJob.ps1 -Tests document_identity,free_end_geometry,column_selection
```
Open a disposable Revit 2024 project and select existing Rebar Tags and/or structural columns.
Click Run Local Job, select the job and confirm. Results appear in C:\KStructAgent\TestResults.
Jobs are claimed by rename to .running, then archived as .running.done-<timestamp>.
If a crash leaves .running, inspect any report and create a new job rather than blindly rerunning.

## Scope and limitations
- document_identity compares the active document and selected tag document using Equals and reports ReferenceEquals separately.
- free_end_geometry checks existing selected Free End leaders in view coordinates. It accepts either nondegenerate orthogonal L or horizontal leader; it does not identify main bars versus stirrups.
- column_selection checks selected structural columns only; it does not invoke the actual drawing command or WPF.
- No writes to RVT, no transactions, no DLL deployment, no automatic model opening, no automatic remote polling or upload.
- Job schema contains only schema=2, job_id and a nonempty allowlisted tests list.
- No credentials, URLs, executable paths or arbitrary commands in jobs.
- Inspect reports before sharing; selected element IDs are included. Do not publish project information to the public repository.
- A PASS proves only the checks actually performed, not that KStruct creates correct drawings.
- Revit runtime compatibility must be tested on Windows; source delivery alone is not a runtime test.
