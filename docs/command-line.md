# The command line

`tapewright-cli` records and converts tapes without opening a window. It comes with every copy of Tapewright, and uses the
same settings, library and folders as the app.

```powershell
tapewright-cli record
```

Run it, then press Play on the VCR. It stops when the tape ends, makes the master and copies that are on in Settings, and
says what the checks found. `tapewright-cli help` lists everything.

## Where it is

- **From the Microsoft Store**: type `tapewright-cli` in any terminal.
- **Portable**: it is beside `Tapewright.exe`. Open a terminal in that folder and type `.\tapewright-cli`, or add the folder to your PATH.

## Examples

| Command | What it does |
|---|---|
| `tapewright-cli add "The Lion King 1994"` | Adds a tape to your library |
| `tapewright-cli record --tape "lion king"` | Records it, and names the files for Plex |
| `tapewright-cli record --name "Summer 1991" --max-minutes 45` | Records a tape that is not in the library, for 45 minutes at most |
| `tapewright-cli record --detach` | Starts recording and returns at once |
| `tapewright-cli status` | Shows the recording, and the files being made |
| `tapewright-cli stop` | Stops the recording, and keeps everything up to there |
| `tapewright-cli convert tape.mkv` | Makes the files from a recording you already have |
| `tapewright-cli recordings` | Lists every recording, with its film and the files made from it |
| `tapewright-cli record --simulate 20 --folder C:\Temp\test` | Tries it all with a test pattern, without a VCR |

## Together with the app

Both can be used at once. If the app is showing the tape, it lets go of the card when a recording starts, shows the
recording live, and goes back to watching afterwards. Its Stop button stops a recording that the command line started, and
`tapewright-cli stop` stops one that the app started.

Recording is a separate program, so closing the terminal does not stop it. Press Ctrl+C to stop it properly.

Files that are finished while neither the app nor the command line is waiting for them are marked in the library, and
backed up if that is on, the next time either one opens it.

## For scripts

`--json` writes the result to the normal output, and everything meant for people to the error output.

```powershell
$result = tapewright-cli record --tape 12 --json | ConvertFrom-Json
if ($LASTEXITCODE -eq 0 -and $result.missingFrames -eq 0) { $result.files }
```

| Code | Meaning |
|---|---|
| 0 | All went well |
| 1 | Something failed. The text says what |
| 2 | The command has a mistake. Nothing was done |
| 3 | Another recording is running |

Lost frames are not a failure, because worn tapes can cause them. Look at `missingFrames` and `soundGaps`.

The command line looks nothing up online and sends no statistics. Only `setup --download` uses the internet, to get FFmpeg.
