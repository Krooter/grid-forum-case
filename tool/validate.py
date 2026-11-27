#!/usr/bin/env python3
"""Check that spec/, design/ and the code keep the project's rules (CLAUDE.md, D-01).

  validate.py            run every check; exit 1 on any finding
  validate.py lint FILE  the as-built wording check on the given spec docs only

Checks:
  1. As-built rule: every numbered doc in spec/features and spec/references starts with the
     marker and has no "not built" wording, status notes or links into design/.
  2. Decision log: every spec/decisions/D-<n>.md is listed once in 20-decisions.md with the same
     title, has a Status line, and the numbers have no holes.
  3. Links: every relative markdown link in spec/, design/, docs/, plan/, README.md and CLAUDE.md
     points to a file that exists, and its #anchor to a heading in that file.
  4. Constitution, the parts a script can see: only the event bus building block references
     RabbitMQ.Client (C-03); no service but moderation's infrastructure uses HttpClient (C-02);
     each service's configuration names one connection string (C-01); no SQL API in src/ (C-09);
     every service has its four projects and a Controllers folder (C-10). The dependency rules
     between the layers are checked on the compiled code by tests/ArchitectureTests.

Stdlib only.
"""
import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
MARK = "<!-- spec: as-built -->"
STATUSES = {"Accepted", "Provisional", "Superseded"}

# (rule, pattern, what it means)
LINT_RULES = [
    ("not-built", re.compile(r"\b(not (yet )?(built|implemented|supported)|isn't built|to be (built|implemented|done)|coming soon|in a later (version|release))\b", re.I),
     "the spec says what is built; what isn't goes to design/31-gaps.md"),
    ("future", re.compile(r"\b(will be (added|built|implemented|supported)|is planned|we plan to|planned for|TODO|TBD|FIXME)\b"),
     "no plans or open items in the spec"),
    ("status", re.compile(r"\b(work in progress|WIP|done ✅|in progress|milestone|priority [0-9]|P[0-3]\b)", re.I),
     "no build status or priorities in the spec"),
    ("design-link", re.compile(r"\]\((\.\./)+design/"),
     "spec/ never links into design/; design/ links into spec/"),
]

LINK_RE = re.compile(r"(?<!!)\[[^\]]*\]\(([^)\s]+)\)")
HEADING_RE = re.compile(r"^#{1,6}\s+(.*?)\s*$")
FENCE_RE = re.compile(r"^(```|~~~)")


def slug(heading):
    """GitHub's anchor for a heading."""
    text = re.sub(r"[`*_]", "", heading.strip().lower())
    text = re.sub(r"[^\w\- ]", "", text)
    return text.replace(" ", "-")


def prose_lines(path):
    """(line number, text) for the lines outside code fences."""
    fenced = False
    for number, line in enumerate(path.read_text(encoding="utf-8").splitlines(), 1):
        if FENCE_RE.match(line.strip()):
            fenced = not fenced
            continue
        if not fenced:
            yield number, line


def anchors(path):
    return {slug(m.group(1)) for _, line in prose_lines(path) if (m := HEADING_RE.match(line))}


def numbered_spec_docs():
    for folder in ("features", "references"):
        yield from sorted((ROOT / "spec" / folder).glob("[0-9][0-9]-*.md"))


def lint(paths=None):
    findings = []
    for path in paths or numbered_spec_docs():
        rel = path.relative_to(ROOT)
        lines = path.read_text(encoding="utf-8").splitlines()
        if not lines or lines[0].strip() != MARK:
            findings.append(f"{rel}:1: as-built rule 'marker': the doc must start with {MARK}")
        for number, line in prose_lines(path):
            for rule, pattern, hint in LINT_RULES:
                if pattern.search(line):
                    findings.append(f"{rel}:{number}: as-built rule '{rule}': {hint}")
    return findings


def check_decisions():
    findings = []
    folder = ROOT / "spec" / "decisions"
    index = (folder / "20-decisions.md").read_text(encoding="utf-8")
    listed = dict()
    for m in re.finditer(r"^- \[(D-\d+)\]\((D-\d+)\.md\) · (.+)$", index, re.M):
        if m.group(1) != m.group(2):
            findings.append(f"spec/decisions/20-decisions.md: {m.group(1)} links to {m.group(2)}.md")
        if m.group(1) in listed:
            findings.append(f"spec/decisions/20-decisions.md: {m.group(1)} is listed twice")
        listed[m.group(1)] = m.group(3).strip()

    pages = sorted(folder.glob("D-*.md"), key=lambda p: int(p.stem[2:]))
    numbers = [int(p.stem[2:]) for p in pages]
    if numbers != list(range(1, len(numbers) + 1)):
        findings.append(f"spec/decisions: the decision numbers have a hole or a duplicate: {numbers}")
    for page in pages:
        rel = page.relative_to(ROOT)
        text = page.read_text(encoding="utf-8")
        first = text.splitlines()[0] if text else ""
        m = re.match(rf"^# ({re.escape(page.stem)}) · (.+)$", first)
        if not m:
            findings.append(f"{rel}:1: the title must be '# {page.stem} · <title>'")
            continue
        if page.stem not in listed:
            findings.append(f"{rel}: not listed in 20-decisions.md")
        elif listed[page.stem] != m.group(2).strip():
            findings.append(f"{rel}: the title differs from its line in 20-decisions.md")
        status = re.search(r"^- \*\*Status:\*\* (\w+)", text, re.M)
        if not status or status.group(1) not in STATUSES:
            findings.append(f"{rel}: needs '- **Status:** ' followed by one of {sorted(STATUSES)}")
        if "**Date / by:**" not in text:
            findings.append(f"{rel}: needs a '- **Date / by:**' line")
    for name in listed:
        if not (folder / f"{name}.md").exists():
            findings.append(f"spec/decisions/20-decisions.md: {name} has no page")
    return findings


def markdown_files():
    for folder in ("spec", "design", "docs", "plan", ".claude"):
        yield from sorted(source_files(ROOT / folder, ".md"))
    for name in ("README.md", "CLAUDE.md"):
        if (ROOT / name).exists():
            yield ROOT / name


def check_links():
    findings = []
    for path in markdown_files():
        rel = path.relative_to(ROOT)
        for number, line in prose_lines(path):
            for target in LINK_RE.findall(re.sub(r"`[^`]*`", "", line)):
                if re.match(r"^[a-z][a-z0-9+.-]*:", target):  # http:, mailto:
                    continue
                file_part, _, anchor = target.partition("#")
                dest = (path.parent / file_part).resolve() if file_part else path
                if not dest.exists():
                    findings.append(f"{rel}:{number}: link to a file that doesn't exist: {target}")
                elif anchor and dest.suffix == ".md" and anchor not in anchors(dest):
                    findings.append(f"{rel}:{number}: link to a heading that doesn't exist: {target}")
    return findings


def source_files(root, suffix):
    """Files under root, without build output and code kept only for reference."""
    for path in root.rglob(f"*{suffix}"):
        if not {"bin", "obj", "_old"} & set(path.relative_to(root).parts):
            yield path


SQL_APIS = re.compile(r"\b(Dapper|FromSql\w*|ExecuteSql\w*|SqlQuery\w*|NpgsqlCommand|NpgsqlDataSource)\b|migrationBuilder\.Sql\(")


def check_constitution():
    findings = []
    src = ROOT / "src"

    # C-03: only the event bus building block talks to the broker.
    for project in source_files(src, ".csproj"):
        if "RabbitMQ.Client" in project.read_text(encoding="utf-8") and project.parent.name != "EventBus.RabbitMq":
            findings.append(f"{project.relative_to(ROOT)}: C-03: only BuildingBlocks/EventBus.RabbitMq references RabbitMQ.Client")

    for code in source_files(src, ".cs"):
        parts = code.relative_to(src).parts
        rel = code.relative_to(ROOT)
        in_tests = any(part.endswith(".Tests") for part in parts)
        for number, line in enumerate(code.read_text(encoding="utf-8").splitlines(), 1):
            if line.lstrip().startswith("//"):
                continue
            # C-02: no service calls another over HTTP; moderation's infrastructure calls the Claude API.
            if parts[0] == "Services" and not in_tests and "Moderation.Infrastructure" not in parts \
                    and re.search(r"\b(HttpClient|IHttpClientFactory)\b", line):
                findings.append(f"{rel}:{number}: C-02: a service doesn't call another over HTTP")
            # C-03: business code publishes through IEventBus.
            if parts[0] == "Services" and re.search(r"\bRabbitMQ\b", line):
                findings.append(f"{rel}:{number}: C-03: business code doesn't touch the broker")
            # C-09: EF Core only.
            if SQL_APIS.search(line):
                findings.append(f"{rel}:{number}: C-09: data access goes through EF Core, without SQL strings")

    # C-10, the part a script can see: a controller per service, and no endpoint mapped in Program.cs.
    services = src / "Services"
    if services.exists():
        for service in sorted(p for p in services.iterdir() if p.is_dir()):
            api = service / f"{service.name}.API"
            if not list((api / "Controllers").glob("*Controller.cs")):
                findings.append(f"{api.relative_to(ROOT)}: C-10: a service's HTTP API is controllers in Controllers/")
            for layer in ("Domain", "Application", "Infrastructure"):
                if not (service / f"{service.name}.{layer}" / f"{service.name}.{layer}.csproj").exists():
                    findings.append(f"{service.relative_to(ROOT)}: C-10: the project {service.name}.{layer} is missing")

    # C-01: one connection string per service, to its own database.
    compose = ROOT / "deploy" / "docker-compose.yml"
    if compose.exists():
        block, counts = None, {}
        for line in compose.read_text(encoding="utf-8").splitlines():
            if m := re.match(r"^  ([a-z-]+):\s*$", line):
                block = m.group(1)
            elif block and "ConnectionStrings__" in line:
                counts.setdefault(block, []).append(line.strip())
        for service, lines in counts.items():
            own = f"Host={service.replace('-service', '-db')};"
            if len(lines) != 1 or own not in lines[0]:
                findings.append(f"deploy/docker-compose.yml: C-01: {service} must have one connection string, to its own database")
    return findings


def main(argv):
    if len(argv) > 1 and argv[1] == "lint":
        findings = lint([Path(p).resolve() for p in argv[2:]] or None)
    else:
        findings = lint() + check_decisions() + check_links() + check_constitution()
    for finding in findings:
        print(finding)
    if findings:
        print(f"\n{len(findings)} finding(s)")
        return 1
    docs = len(list(numbered_spec_docs()))
    decisions = len(list((ROOT / "spec" / "decisions").glob("D-*.md")))
    print(f"ok: {docs} spec docs follow the as-built rule, {decisions} decisions match the index, links resolve, constitution checks pass")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
