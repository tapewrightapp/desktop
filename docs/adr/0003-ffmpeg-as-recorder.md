# 3. Use FFmpeg as the recorder

Status: proposed, pending a full-tape test

FFmpeg lets Tapewright watch the signal while recording. A 35-second capture had no
missing frames, but recordings lasting hours are unproven. If the full-tape test fails,
VirtualDub2 becomes the recorder and the rest of the design stays the same.

VirtualDub2 is GPL, so none of its code may be copied into this MIT project.
