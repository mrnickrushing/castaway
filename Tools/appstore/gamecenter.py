#!/usr/bin/env python3
"""Puts Last Tide's Game Center boards and feats on App Store Connect from docs/appstore/gamecenter.json, with each
feat's picture from docs/appstore/gamecenter/<id>.png (Tools/art/feat_badges.py). Game/Platform/Lookout.cs posts to
the same ids. Anything already there (matched by id) is left as it is, so running it again only adds what's missing.

  python3 Tools/appstore/gamecenter.py   # needs APP_STORE_CONNECT_PRIVATE_KEY / _KEY_IDENTIFIER / _ISSUER_ID and PyJWT

New boards and feats go live with the next app version sent for review (add them to it on App Store Connect, or the
version's Game Center section picks them up).
"""
import json
import os
import sys
import urllib.request

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from iap import call, pages, BUNDLE_ID  # noqa: E402

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
SPEC = json.load(open(os.path.join(ROOT, "docs", "appstore", "gamecenter.json")))
PICS = os.path.join(ROOT, "docs", "appstore", "gamecenter")


def rel(kind, id_):
    return {"data": {"type": kind, "id": id_}}


def detail_for(app_id):
    got = call("GET", "/v1/apps/%s/gameCenterDetail" % app_id, ok404=True)
    if got and got.get("data"):
        return got["data"]["id"]
    made = call("POST", "/v1/gameCenterDetails", {"data": {"type": "gameCenterDetails", "attributes": {},
                                                          "relationships": {"app": rel("apps", app_id)}}})
    print("Game Center turned on for the app")
    return made["data"]["id"]


def upload_picture(loc_id, png, name):
    pic = call("POST", "/v1/gameCenterAchievementImages", {"data": {
        "type": "gameCenterAchievementImages", "attributes": {"fileName": name, "fileSize": len(png)},
        "relationships": {"gameCenterAchievementLocalization": rel("gameCenterAchievementLocalizations", loc_id)}}})["data"]
    for op in pic["attributes"]["uploadOperations"]:
        req = urllib.request.Request(op["url"], data=png[op["offset"]:op["offset"] + op["length"]], method=op["method"],
                                     headers={h["name"]: h["value"] for h in op.get("requestHeaders", [])})
        with urllib.request.urlopen(req) as r:
            r.read()
    call("PATCH", "/v1/gameCenterAchievementImages/" + pic["id"], {"data": {
        "type": "gameCenterAchievementImages", "id": pic["id"],
        "attributes": {"uploaded": True}}})


def main():
    app = [a for a in call("GET", "/v1/apps?filter[bundleId]=%s" % BUNDLE_ID)["data"] if a["attributes"]["bundleId"] == BUNDLE_ID][0]
    detail = detail_for(app["id"])

    have = {b["attributes"]["vendorIdentifier"]: b for b in pages("/v1/gameCenterDetails/%s/gameCenterLeaderboards?limit=200" % detail)}
    for b in SPEC["boards"]:
        if b["id"] in have:
            made = have[b["id"]]
            if pages("/v1/gameCenterLeaderboards/%s/localizations" % made["id"]):
                print("board %s already there" % b["id"]); continue
        else:
            made = call("POST", "/v1/gameCenterLeaderboards", {"data": {"type": "gameCenterLeaderboards", "attributes": {
                "referenceName": b["ref"], "vendorIdentifier": b["id"], "defaultFormatter": "INTEGER",
                "submissionType": "BEST_SCORE", "scoreSortType": "DESC"},
                "relationships": {"gameCenterDetail": rel("gameCenterDetails", detail)}}})["data"]
        call("POST", "/v1/gameCenterLeaderboardLocalizations", {"data": {"type": "gameCenterLeaderboardLocalizations", "attributes": {
            "locale": "en-US", "name": b["name"], "formatterSuffix": b["suffix"], "formatterSuffixSingular": b["suffixOne"]},
            "relationships": {"gameCenterLeaderboard": rel("gameCenterLeaderboards", made["id"])}}})
        print("board %s added" % b["id"])

    have = {a["attributes"]["vendorIdentifier"]: a for a in pages("/v1/gameCenterDetails/%s/gameCenterAchievements?limit=200" % detail)}
    for f in SPEC["feats"]:
        if f["id"] in have and not pages("/v1/gameCenterAchievements/%s/localizations" % have[f["id"]]["id"]):
            made = have[f["id"]]          # made, but its words never arrived: add them (and the picture) below
        elif f["id"] in have:
            # A picture whose upload didn't finish (an earlier run stopped) is sent again.
            for loc in pages("/v1/gameCenterAchievements/%s/localizations" % have[f["id"]]["id"]):
                pic = call("GET", "/v1/gameCenterAchievementLocalizations/%s/gameCenterAchievementImage" % loc["id"], ok404=True)
                state = ((pic or {}).get("data") or {}).get("attributes", {}).get("assetDeliveryState") or {}
                if state.get("state") in ("UPLOAD_COMPLETE", "COMPLETE"):
                    continue
                if pic and pic.get("data"):
                    call("DELETE", "/v1/gameCenterAchievementImages/" + pic["data"]["id"])
                with open(os.path.join(PICS, f["id"] + ".png"), "rb") as fh:
                    upload_picture(loc["id"], fh.read(), f["id"] + ".png")
                print("feat %s: picture sent again" % f["id"])
            print("feat %s already there" % f["id"]); continue
        else:
            made = None
        made = made or call("POST", "/v1/gameCenterAchievements", {"data": {"type": "gameCenterAchievements", "attributes": {
            "referenceName": f["name"], "vendorIdentifier": f["id"], "points": f["points"],
            "showBeforeEarned": True, "repeatable": False},
            "relationships": {"gameCenterDetail": rel("gameCenterDetails", detail)}}})["data"]
        loc = call("POST", "/v1/gameCenterAchievementLocalizations", {"data": {"type": "gameCenterAchievementLocalizations", "attributes": {
            "locale": "en-US", "name": f["name"], "beforeEarnedDescription": f["before"], "afterEarnedDescription": f["after"]},
            "relationships": {"gameCenterAchievement": rel("gameCenterAchievements", made["id"])}}})["data"]
        with open(os.path.join(PICS, f["id"] + ".png"), "rb") as fh:
            upload_picture(loc["id"], fh.read(), f["id"] + ".png")
        print("feat %s added" % f["id"])


if __name__ == "__main__":
    main()
