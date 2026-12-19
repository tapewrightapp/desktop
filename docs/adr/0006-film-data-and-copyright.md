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
  AI-based application, which Tapewright will be once it offers AI enhancement. They also forbid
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

So Tapewright uses the one part of a barcode that is official: its first digits, which GS1 gives to one
company. When a tape without a barcode is added or selected, it sends the title to these sources, in this
order, and stops when one knows the film:

1. [UPCitemdb](https://www.upcitemdb.com/wp/docs/main/development/api-rate-limits/), about 1 second.
2. [MusicBrainz](https://musicbrainz.org/doc/MusicBrainz_API), about 1 second, for concerts and music videos.

UPCitemdb's names come from shops and sellers. They are never shown, and a barcode is kept only if:

- its check digit is right and a known studio issued it (`Studios.cs`);
- the listing names this film, and not a sequel or another film in the list;
- the listing is for a US tape, and any catalogue number in it agrees with the barcode.

The studio comes from the barcode. The edition's name and year still come from listings, so the user
confirms the edition against the box. Until then nothing is saved, and answers are remembered only until
the app closes.

UPCitemdb's documentation allows 40 searches a day for each connection, but on 2026-12-19 the service
itself reported 20. Its [general terms](https://www.upcitemdb.com/terms) mention registration and do not
cover storage. Recheck them before the first public release.

**Opened in the browser only:** [ctlgs](https://ctlgs.org/about/), VHSCollector, Video Collector and eBay.
None offers a public API without a key. The `robots.txt` of ctlgs keeps automated tools out of its search
and API. That is not a law, but an app sent to many people should respect it.

**Tested and not used:** the French national library (good, but for tapes sold in France), the Library of Congress (cannot filter for tapes, and returned none), Harvard and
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
