namespace Tapewright.Cli;

internal static class Help
{
    public const string Text = """
        Records VHS tapes without opening the app's window. It uses the app's settings and library.

        tapewright-cli record     Record a tape, and make its files. Run this, then press Play on the VCR.
            --tape <title>        A tape from your library, by title or number. The files get its name.
            --name <name>         A name for the files of a tape that is not in the library.
            --folder <folder>     Save here this time, instead of the folder in Settings.
            --record-only         Only record. Make no master or copies.
            --until-stopped       Do not stop when the tape ends.
            --max-minutes <n>     Stop after this long at the latest.
            --detach              Return as soon as the recording has started. It goes on by itself.
            --no-wait             Return when the tape ends. The files go on being made.
            --video <id>, --sound <id>, --socket <pin>
                                  Use another source. "devices" lists them.
            --simulate <seconds>  Record a test pattern, to try this without a VCR.

        tapewright-cli stop       Stop the recording, also one that the window started. Nothing is lost.
        tapewright-cli status     Show the recording, and the files being made.
        tapewright-cli convert <recording>
                                  Make the files from a recording. Takes --tape, --name, --folder and --no-wait.
        tapewright-cli check <master>
                                  Play a master again, to see whether it has changed since it was made.
        tapewright-cli recordings List every recording, newest first, with its film and the files made from it.
        tapewright-cli tapes      List the tapes in your library.
        tapewright-cli add "<title> <year>"
                                  Add a tape to your library.
        tapewright-cli devices    List capture cards and sound sources.
        tapewright-cli setup      Find FFmpeg. With --download it is downloaded if there is none that works.
        tapewright-cli version    Show the version.

        --json works with every command, and gives the result in a form for other programs.
        Ctrl+C stops a recording properly. Closing the terminal does not stop it.
        It returns 0 if all went well, 1 if something failed, 2 for a mistake in the command, and
        3 if another recording is running.
        """;
}
