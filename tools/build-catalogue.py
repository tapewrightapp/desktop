"""Builds movies.db, the list of films the app searches, from Wikidata.

Wikidata's data is CC0, which puts it in the public domain. Only facts are taken: titles, years,
running times and ID numbers. No posters, plots or other creative work.

    python tools/build-catalogue.py movies.db

With --answers, each answer is kept in that folder. A recent one is used again, and an older one if Wikidata is down.
"""

import argparse
import contextlib
import csv
import datetime
import hashlib
import http.client
import io
import pathlib
import sqlite3
import time
import urllib.error
import urllib.parse
import urllib.request

ENDPOINT = "https://query.wikidata.org/sparql"

# The last big studio release on VHS was in 2006.
LAST_YEAR = 2007

# How long a kept answer counts as recent. Old films change little.
RECENT = 7 * 24 * 3600

# What goes wrong when Wikidata is busy.
FAILURES = (urllib.error.URLError, http.client.HTTPException, TimeoutError)

KINDS = {
    "Q11424": "film",
    "Q29168811": "film",  # animated feature film
    "Q202866": "film",  # animated film
    "Q24862": "short",
    "Q506240": "tv",  # television film
    "Q1261214": "tv",  # television special
    "Q5398426": "tv",  # television series
}

QUERY = """
SELECT ?f ?fLabel ?year ?imdb ?tmdb ?minutes ?links WHERE {
  ?f wdt:P31 wd:%s; wdt:P345 ?imdb; wdt:%s ?date; wikibase:sitelinks ?links.
  FILTER(?date >= "%d-01-01T00:00:00Z"^^xsd:dateTime && ?date < "%d-01-01T00:00:00Z"^^xsd:dateTime)
  BIND(YEAR(?date) AS ?year)
  OPTIONAL { ?f wdt:P4947 ?tmdb }
  OPTIONAL { ?f wdt:P2047 ?minutes }
  SERVICE wikibase:label { bd:serviceParam wikibase:language "en,mul". }
}
"""


def spans(kind):
    """Splits the years so that no single query runs too long."""
    edges = [1888, 1920, 1930, 1940, 1950, 1960, 1970, 1975, 1980, 1984, 1987, 1990]
    edges += [1992, 1994, 1996, 1998, 2000, 2001, 2002, 2003, 2004, 2005, 2006, LAST_YEAR]
    return zip(edges, edges[1:]) if kind == "Q11424" else [(1888, 1980), (1980, 1995), (1995, LAST_YEAR)]


def films_of(item, date, first, last, user_agent, answers):
    """Asks for the years before last. If that is too much for Wikidata, it asks for half of them at a time."""
    single = last - first <= 1
    middle = (first + last) // 2
    whole = QUERY % (item, date, first, last)
    # An earlier build that was cut short has split these years already.
    if single or is_recent(whole, answers) or not is_recent(QUERY % (item, date, first, middle), answers):
        try:
            return rows(whole, user_agent, answers, 6 if single else 2)
        except FAILURES:
            if single:
                raise
    print(f"Splitting {first}-{last - 1}", flush=True)
    return [row for part in ((first, middle), (middle, last)) for row in films_of(item, date, *part, user_agent, answers)]


def kept_at(query, answers):
    return answers / f"{hashlib.sha256(query.encode()).hexdigest()[:16]}.csv"


def is_recent(query, answers):
    if not answers:
        return False
    kept = kept_at(query, answers)
    return kept.exists() and time.time() - kept.stat().st_mtime < RECENT


def rows(query, user_agent, answers, attempts):
    if not answers:
        return read(ask(query, user_agent, attempts))
    answers.mkdir(parents=True, exist_ok=True)
    kept = kept_at(query, answers)
    if is_recent(query, answers):
        return read(kept.read_text("utf-8"))
    try:
        text = ask(query, user_agent, attempts)
    except FAILURES:
        if not kept.exists():
            raise
        day = datetime.date.fromtimestamp(kept.stat().st_mtime)
        print(f"::warning::Wikidata did not answer. Used its answer of {day}.", flush=True)
        return read(kept.read_text("utf-8"))
    part = kept.with_suffix(".part")
    part.write_text(text, "utf-8", newline="")
    part.replace(kept)
    return read(text)


def read(text):
    return list(csv.DictReader(io.StringIO(text)))


def ask(query, user_agent, attempts):
    request = urllib.request.Request(
        ENDPOINT,
        data=urllib.parse.urlencode({"query": query}).encode(),
        headers={"User-Agent": user_agent, "Accept": "text/csv"},
    )
    for attempt in range(attempts):
        try:
            with urllib.request.urlopen(request, timeout=70) as answer:
                text = answer.read().decode("utf-8")
                if "java.util.concurrent.TimeoutException" in text:
                    raise TimeoutError("Wikidata ran out of time")
                if not text.endswith("\n"):
                    raise TimeoutError("Wikidata stopped in the middle of its answer")
                time.sleep(1)  # Be gentle with a shared service.
                return text
        except FAILURES as problem:
            print(f"Attempt {attempt + 1}: {problem!r}", flush=True)
            if attempt == attempts - 1:
                raise
            time.sleep(5 * (attempt + 1))


def main():
    options = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    options.add_argument("output", type=pathlib.Path)
    options.add_argument("--user-agent", default="film-catalogue-builder/1.0")
    options.add_argument("--answers", type=pathlib.Path)
    options = options.parse_args()

    films = {}
    for item, kind in KINDS.items():
        date = "P580" if item == "Q5398426" else "P577"  # A series has a start, not a release.
        for first, last in spans(item):
            found = films_of(item, date, first, last, options.user_agent, options.answers)
            print(f"{kind:5} {first}-{last - 1}: {len(found)} rows", flush=True)
            for row in found:
                number = int(row["f"].rsplit("Q", 1)[1])
                if row["fLabel"] == f"Q{number}" or not row["imdb"].startswith("tt"):
                    continue  # No English title, or not an ID for a film.
                film = films.setdefault(number, {
                    "title": row["fLabel"], "year": 9999, "kind": kind, "imdb": row["imdb"],
                    "tmdb": None, "minutes": None, "links": int(row["links"]),
                })
                film["year"] = min(film["year"], int(row["year"]))
                # TMDB numbers films and series separately, and P4947 is only for films.
                film["tmdb"] = film["tmdb"] or (int(row["tmdb"]) if row["tmdb"].isdigit() else None)
                if row["minutes"]:
                    with contextlib.suppress(ValueError):
                        film["minutes"] = film["minutes"] or round(float(row["minutes"])) or None

    options.output.unlink(missing_ok=True)
    with contextlib.closing(sqlite3.connect(options.output)) as db:
        db.executescript("""
            CREATE TABLE film (
                id INTEGER PRIMARY KEY, title TEXT NOT NULL, year INTEGER NOT NULL, kind TEXT NOT NULL,
                imdb TEXT NOT NULL, tmdb INTEGER, minutes INTEGER, fame INTEGER NOT NULL) STRICT;
            CREATE VIRTUAL TABLE film_search USING fts5(
                title, content='film', content_rowid='id', tokenize='unicode61 remove_diacritics 2', prefix='2 3');
            CREATE TABLE about (built TEXT NOT NULL, source TEXT NOT NULL, licence TEXT NOT NULL) STRICT;
        """)
        db.executemany(
            "INSERT INTO film VALUES (?, ?, ?, ?, ?, ?, ?, ?)",
            [(n, f["title"], f["year"], f["kind"], f["imdb"], f["tmdb"], f["minutes"], f["links"])
             for n, f in sorted(films.items())],
        )
        db.execute("INSERT INTO film_search (film_search) VALUES ('rebuild')")
        db.execute("INSERT INTO film_search (film_search) VALUES ('optimize')")
        db.execute("INSERT INTO about VALUES (?, 'Wikidata', 'CC0 1.0')", [datetime.date.today().isoformat()])
        db.commit()
        db.execute("VACUUM")
    print(f"{len(films)} titles, {options.output.stat().st_size / 1e6:.1f} MB")


if __name__ == "__main__":
    main()
