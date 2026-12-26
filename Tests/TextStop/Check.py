"""Check isolated Stop patch logs, including the original dead-host order."""
from pathlib import Path
import sys


def lines(path, prefix):
    return [s.split()[1:] for s in Path(path).read_text(
        encoding="utf-8-sig", errors="replace").splitlines() if s.startswith(prefix+" ")]


def fields(row):
    return dict(x.split("=", 1) for x in row if "=" in x)


def check_exit(path):
    rows = lines(path, "EXIT")
    args = fields(rows[0])
    assert args["backend"] == "Direct3D11"
    assert rows[-1][1:] == ["exit=0", "errors=0", "stopErrors=0", "homes=7"], path
    assert not any(r[1] in ("StopException", "refused", "unexpectedReentry") for r in rows)
    hit = []
    before = None
    for i in range(7):
        en = (args["englishFirst"] == "True") != bool(i % 2)
        case = ("en" if en else "zh")+str(i)
        group = [r[1:] for r in rows if r[0] == case]

        def at(key):
            matches = [fields(r) for r in group if r[0] == key]
            assert len(matches) == 1, (path, case, key)
            return matches[0]

        start = at("accepted")
        if before is not None:
            assert start["before"] == before
        home = at("pendingHome" if i < 6 else "confirmedHome")
        menu = at("menu")
        assert start["after"] == home["s"] == menu["s"]
        assert start["runner"] == home["r"] == menu["r"]
        assert home["step"] == ("Reveal" if i < 6 else "Confirm")
        if i < 6:
            assert home["owns"] == home["media"] == home["pendingStage"] == "True"
        if args["tokens"] == "True":
            mgr = at("managerToken")
            if mgr["dialogueAlive"] == "True" and mgr["tmpAlive"] == "False" and mgr["owns"] == "True":
                assert mgr["getterClrNull"] == "True" and mgr["tmpClrNull"] == "False"
                assert menu["owns"] == menu["building"] == "False"
                hit.append(case)
        for end in (at("sceneUnloaded"), menu):
            assert end["step"] == "Cancelled"
            assert all(end[k] == "False" for k in ("same", "file", "trial", "managerAlive", "media", "pendingStage"))
        assert at("clean=True")["menu"] == "True"
        before = menu["liveS"]
    print(Path(path).name, "7 clean homes, dead-host retirement cases", hit)
    return (args["englishFirst"], args["tokens"]), len(hit)


def main(paths):
    modes = set()
    hits = 0
    for filename in paths:
        if lines(filename, "EXIT"):
            mode, count = check_exit(filename)
            modes.add(mode)
            hits += count
        elif lines(filename, "STOP"):
            rows = lines(filename, "STOP")
            assert rows[-1][1:] == ["exit=0", "errors=0", "homes=4"]
            for lang, row in (("zh", "291"), ("en", "288")):
                confirmed = [r for r in rows if r[0] == lang+"Confirm"]
                assert len(confirmed) == 2
                assert fields(confirmed[0]) == dict.fromkeys(("specificStop", "sentinel", "duplicate", "natural",
                    "append", "force", "nativeGone", "revoked"), "True")
                assert fields(confirmed[1]) == {"line": row, "wait": "Confirm", "textPreserved": "True",
                                                "locale": "zh-Hans" if lang == "zh" else "en"}
                assert [lang+"Replace", "line="+row, "oldOwnerRejected=True", "newHandleSurvived=True"] in rows
            modes.add("ownership")
        else:
            rows = lines(filename, "P5b")
            assert rows[-1][0] == "exit=0" and rows[-1][-2:] == ["errors=0", "stage=complete"]
            assert [fields(r)["result"] for r in rows if r[0] == "route"] == ["20", "24"]
            modes.add("choice")
    assert {("False", "True"), ("True", "True"), ("False", "False"), "ownership", "choice"} <= modes
    assert hits > 0, "Passing exits but no sample of the original race, repeat with tokens"
    print("Original race covered, normal and replacement reveals, both choices and wait controls passed")


if __name__ == "__main__":
    main(sys.argv[1:])
