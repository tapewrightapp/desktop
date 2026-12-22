# 6. Film data, covers and staying clear of copyright trouble

Status: accepted, 2026-12-19

This records how the project limits risk. It is not legal advice.

## Decision

- **Film facts come from Wikidata**, whose data is
  [public domain (CC0)](https://www.wikidata.org/wiki/Wikidata:Licensing). Tapewright uses titles,
  years, running times and ID numbers. `tools/build-catalogue.py` turns them into a file that is
  searched offline, so nothing about a user's collection leaves their computer.
- **Tapewright never ships, downloads or hosts posters.** It draws its own covers, and users can add
  a picture of their own tape.
- **Plex supplies the real posters.** Tapewright names files the way
  [Plex matches them](https://support.plex.tv/articles/naming-and-organizing-your-movie-media-files/),
  such as `The Lion King (1994) {imdb-tt0110357}`, and Plex fetches the artwork under its own terms.

## Sources turned down

- **TMDB.** Its [API terms](https://www.themoviedb.org/api-terms-of-use) forbid use with an
  AI-based application, and Tapewright has an upscaler that uses a trained model. They also forbid
  keeping data for more than six months and make the developer cover TMDB's legal costs.
- **IMDb's data files.** They are for
  [personal and non-commercial use](https://developer.imdb.com/non-commercial-datasets/), so they
  cannot be passed on in an MIT-licensed project. Using an IMDb ID as a plain reference is fine.
- **Harvard Library's catalogue.** It is CC0 and lists some VHS releases, but mostly art films and
  archives. It had no Jurassic Park or Aladdin on VHS, and the records sampled had no barcodes.
- **Wikipedia's poster images.** They are [not free to reuse](https://en.wikipedia.org/wiki/Template:Non-free_poster).

## VHS editions and barcodes

GS1 runs the official barcode registry. It can tell who owns a barcode, but not which barcodes a film has,
and its free service is for people, 30 lookups a day. No open, official list of VHS releases exists.

A source is used only if its terms allow a paid app, without a monthly fee. When a tape without a barcode is
added or selected, Tapewright sends its title to every such source and combines what they know. A scanned
barcode is looked up in the same order, stopping at the first answer. With no source for US tapes, the user
types or scans the barcode, and `Studios.cs` still names the studio from its first digits, offline.

**Tapewright's own VHS list** comes first. The [vhs-database](https://github.com/tapewrightapp/vhs-database)
repository collects US editions from tapes people own, under CC0, with each film's Wikidata number. Only records a
person checked against the box ("verified") are copied into the app, by `tools/update-vhs-list.ps1`, into
`packaging/vhs-releases.csv`, with the commit they came from beside it. It is read on this computer, so it works with
lookups online turned off and sends nothing. Its editions are matched to a film by Wikidata number, not by title, and
several printings may share a barcode. No seller listings or restricted databases go into it.

**Dropped on 2026-12-22:** UPCitemdb and MusicBrainz. UPCitemdb's free access allows 20 searches a day, its
terms do not cover storage, and commercial use is reported to need a paid plan. MusicBrainz's web service is
free only for non-commercial use, and it found 2 editions in 10 tapes. The code is in the history before
that date, should either agree to free use.

The first digits of a barcode are official: GS1 gives them to one company. Tapewright scores each edition:

| Evidence | Points |
|---|---|
| A known studio issued the barcode (`Studios.cs`), or a catalogue names the distributor | 5 |
| Each further listing that agrees, up to three | 1 |
| The listing's catalogue number is part of its barcode | 3 |
| The title is exactly the film's | 1 |
| The edition has a name | 1 |
| Its year is known | 1 |
| A catalogue, unlike a shop, gives it another title | -4 |
| It claims to be older than the film | -6 |

Five points or more are shown. The rest may be small distributors or seller mistakes, so they stay behind a
button and carry a warning. The user always confirms the edition against the box.

Answers from the French library (Open Licence, with source and date) are kept for 90 days. A source whose
terms do not cover storage is remembered only until the app closes.

A film's editions are asked of every source at once, so their order does not matter. A barcode is asked of one
after another, to save the daily limits. Tapewright counts how fast each source is, and how many editions only
it knew. Point at the sources in the library to see it. `OnlineBenchmark.cs` compares them with ten real tapes.

**Tapes sold in France** come from the [French national library](https://api.bnf.fr/fr/api-sru-catalogue-general),
only when the user asks or turns it on in Settings. Its records are under the Open Licence, so the source and date are shown with each
one. These are SECAM or PAL tapes, which most American recorders cannot play.

**Opened in the browser only:** [ctlgs](https://ctlgs.org/about/), VHSCollector, Video Collector and eBay.
None offers a public API without a key. The `robots.txt` of ctlgs keeps automated tools out of its search
and API. That is not a law, but an app sent to many people should respect it.

**Tested and not used:** the Library of Congress (cannot filter for tapes, and returned none), Harvard and
Open Library (nothing found), the German and Swedish national libraries (almost nothing), K10plus (four
results for Toy Story, but no licence confirmed), Finna (refused access) and the Internet Archive (mostly
copies of the tapes themselves).

## Copying commercial tapes

US law does not clearly allow or forbid copying a tape you own for yourself. The Copyright Office
has [declined to call it fair use in general](https://cdn.loc.gov/copyright/1201/2021/2021_Section_1201_Registers_Recommendation.pdf).
Being non-commercial helps, but does not settle it.

Making a recording tool is a separate question. In March 2026 the Supreme Court held that a service
provider is liable for what its users do only if it
[encouraged infringement or offered a service tailored to it](https://fairuse.stanford.edu/case/cox-communications-inc-v-sony-music-entertainment).
Separately, [17 U.S.C. § 1201](https://www.law.cornell.edu/uscode/text/17/1201) forbids offering
tools mainly designed to get around copy protection.

## Rules for the project

- No feature, setting, document or accepted contribution that removes or avoids copy protection.
  If a capture card refuses a tape, Tapewright reports that and stops.
- No sharing, uploading or downloading of recordings.
- Describe Tapewright as a tool for preserving tapes you own.
- No film frames, posters or studio logos in the repository, website or screenshots. Use the
  simulated tape.
- Film names only identify a tape. Never suggest that a studio is involved.

## Costs

- Wikidata marks only about 1,500 films as released on VHS, so the list covers films and television
  up to 2006 instead, when studios stopped releasing on VHS. Later films would mostly add remakes
  that share a title with the tape. Anything missing can be typed in.
- No open list of VHS barcodes was found, so Tapewright learns each barcode the first time it is scanned.
- The list is 20 MB and is attached to releases rather than kept in the repository.
