"""Exercise Customer sign-in, ride home and history on one physical Android phone."""
import argparse
import json
import re
import subprocess
import sys
import time
import urllib.request
import uuid
import xml.etree.ElementTree as ET


PACKAGE = "pk.quettaride.customer"
FIXTURE = "03000000001"
LOCAL = "3000000001"
ORIGIN = "http://127.0.0.1:5288"


def labels(node):
    return (node.get("text", "").strip(), node.get("content-desc", "").strip())


def find(nodes, label):
    return next((n for n in nodes if label in labels(n)), None)


def tab(nodes, label):
    return next((n for n in nodes if n.get("clickable") == "true" and
                 any(x in (label, label + ", selected") for x in labels(n))), None)


def editor(nodes, description):
    return next((n for n in nodes if n.get("class", "").endswith("EditText")
                 and description in labels(n)), None)


def local_api(adb):
    mapping = adb("reverse", "--list")
    if not any(line.split()[-2:] == ["tcp:5288", "tcp:5288"] for line in mapping.splitlines()):
        raise RuntimeError("The phone needs the USB reverse mapping for port 5288.")
    http = urllib.request.build_opener(urllib.request.ProxyHandler({}))
    for path, key, expected in (("/health/live", "service", "City Ride"), ("/api/info", "development", True)):
        with http.open(ORIGIN + path, timeout=5) as response:
            if response.geturl() != ORIGIN + path or json.load(response).get(key) != expected:
                raise RuntimeError("The local endpoint did not identify itself as the City Ride development API.")


class Phone:
    def __init__(self, executable, serial):
        self.command = [executable] + (["-s", serial] if serial else ["-d"])
        self.dump = "/data/local/tmp/qr-customer-" + uuid.uuid4().hex + ".xml"

    def adb(self, *args):
        try:
            result = subprocess.run(self.command + list(args), capture_output=True, timeout=20)
        except subprocess.TimeoutExpired:
            raise RuntimeError("The phone timed out responding to Android debugging.") from None
        if result.returncode:
            raise RuntimeError("Android could not complete the device command. Check the USB connection and unlock the screen.")
        return result.stdout.decode("utf-8", "replace")

    def nodes(self):
        data = self.adb("shell", f"uiautomator dump --compressed {self.dump} >/dev/null && cat {self.dump}")
        try:
            root = ET.fromstring(data.strip())
        except ET.ParseError as exc:
            raise RuntimeError("Could not read the Android screen. Close any system dialog and try again.") from exc
        return [n for n in root.iter("node") if n.get("package") == PACKAGE and n.get("enabled") == "true"]

    def wait(self, predicate, hint, seconds=25):
        end = time.monotonic() + seconds
        while time.monotonic() < end:
            nodes = self.nodes()
            if predicate(nodes):
                return nodes
            time.sleep(.35)
        raise RuntimeError(hint)

    def foreground(self):
        focus = self.adb("shell", "dumpsys window | grep 'mCurrentFocus='")
        if not re.search(r"mCurrentFocus=.*\bpk\.quettaride\.customer/", focus):
            raise RuntimeError("Bring City Ride Customer to the foreground and dismiss any system dialog.")

    def tap(self, node):
        if node is None:
            raise RuntimeError("The expected Customer control is not visible. Check the screen language and try again.")
        coords = re.fullmatch(r"\[(\d+),(\d+)\]\[(\d+),(\d+)\]", node.get("bounds", ""))
        if not coords:
            raise RuntimeError("Android did not report visible bounds for the control.")
        left, top, right, bottom = map(int, coords.groups())
        if right <= left or bottom <= top:
            raise RuntimeError("The expected control is outside the visible screen.")
        self.foreground()
        self.adb("shell", "input", "tap", str((left + right) // 2), str((top + bottom) // 2))

    def digits(self, node, value, placeholder):
        current = node.get("text", "").strip()
        if current == value:
            return
        if current not in ("", placeholder):
            raise RuntimeError("An input already contains a different value. Clear it on the phone before running the test.")
        self.tap(node)
        self.foreground()
        self.adb("shell", "input", "text", value)
        if re.search(r"\b(?:mInputShown|mIsInputViewShown)=true\b", self.adb("shell", "dumpsys input_method")):
            self.adb("shell", "input", "keyevent", "KEYCODE_BACK")

    def sign_in(self, nodes):
        local_api(self.adb)
        if find(nodes, "Sign in") is not None:
            label = "Sign in with an existing SMS account"
            if find(nodes, label) is None:
                view = next(n for n in nodes if n.get("scrollable") == "true")
                left, top, right, bottom = map(int, re.findall(r"\d+", view.get("bounds", "")))
                x = str((left + right) // 2)
                self.adb("shell", "input", "swipe", x, str(bottom - 24), x, str(top + 24), "400")
                nodes = self.wait(lambda ns: find(ns, label) is not None, "Find the existing SMS account option.")
            self.tap(find(nodes, label))
            nodes = self.wait(lambda ns: find(ns, "Send code") is not None, "Open the SMS sign-in form.")
        if editor(nodes, "API server") is None:
            self.tap(find(nodes, "Connection settings"))
            nodes = self.wait(lambda ns: editor(ns, "API server") is not None, "Open Connection settings in Customer.")
        if editor(nodes, "API server").get("text", "").strip().rstrip("/") != ORIGIN:
            raise RuntimeError("For this test set API server in Customer to http://127.0.0.1:5288.")
        number = editor(nodes, "Mobile number")
        if number is None:
            raise RuntimeError("The mobile number input is not visible.")
        self.digits(number, LOCAL, "3001234567")
        nodes = self.wait(lambda ns: editor(ns, "Mobile number") is not None and
                          editor(ns, "Mobile number").get("text") == LOCAL and find(ns, "Send code") is not None,
                          "The fixture number and Send code must both be visible.")
        self.tap(find(nodes, "Send code"))
        nodes = self.wait(lambda ns: find(ns, "Verify your number") is not None,
                          "The phone did not reach verification. Check the app's error and USB connection.")
        if find(nodes, "+92" + LOCAL) is None and find(nodes, FIXTURE) is None:
            raise RuntimeError("The verification screen does not show the test number.")
        code = next((m[1] for n in nodes for label in labels(n)
                     if (m := re.fullmatch(r"Development OTP\D+(\d{6})", label))), None)
        field = editor(nodes, "Six-digit code")
        if code is None or field is None:
            raise RuntimeError("The verification screen must show a development code and its input.")
        print("PASS Customer requested a development code through the phone.", flush=True)
        self.digits(field, code, "000000")
        nodes = self.wait(lambda ns: find(ns, "Verify") is not None and editor(ns, "Six-digit code") is not None
                          and editor(ns, "Six-digit code").get("text") == code, "The Verify control was not ready.")
        self.tap(find(nodes, "Verify"))
        return self.wait(lambda ns: tab(ns, "Ride") is not None, "Sign-in did not reach the signed-in Customer tabs.")

    def run(self):
        component = next((line.strip() for line in self.adb("shell", "cmd", "package", "resolve-activity", "--brief",
                         "-a", "android.intent.action.MAIN", "-c", "android.intent.category.LAUNCHER", PACKAGE).splitlines()
                         if line.strip().startswith(PACKAGE + "/")), None)
        if not component:
            raise RuntimeError("Install the City Ride Customer APK first.")
        self.adb("shell", "am", "start", "-W", "-n", component)
        nodes = self.wait(lambda ns: tab(ns, "Ride") is not None or find(ns, "Sign in") is not None or find(ns, "Sign in by phone") is not None,
                          "Open the English Customer sign-in or dashboard screen. Finish any already pending verification.")
        if tab(nodes, "Ride") is None:
            nodes = self.sign_in(nodes)
            print("PASS Customer signed in on the phone.", flush=True)
        else:
            print("Using the existing Customer session.", flush=True)
        self.tap(tab(nodes, "History"))
        nodes = self.wait(lambda ns: find(ns, "Trip history") is not None and tab(ns, "Ride") is not None,
                          "Customer history did not load.")
        print("PASS Trip history loaded on the phone.", flush=True)
        self.tap(tab(nodes, "Ride"))
        self.wait(lambda ns: find(ns, "Ride, selected") is not None and find(ns, "Trip history") is None,
                  "Customer did not return to the Ride tab.")
        print("PASS Returned to Ride on the phone.", flush=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--adb", default="adb")
    parser.add_argument("--serial")
    args = parser.parse_args()
    phone = Phone(args.adb, args.serial)
    try:
        phone.run()
    except (RuntimeError, OSError, ValueError, subprocess.TimeoutExpired) as error:
        print(f"Customer test stopped: {error}", flush=True)
        sys.exit(1)
    finally:
        try:
            phone.adb("shell", "rm", "-f", phone.dump)
        except (RuntimeError, OSError, subprocess.TimeoutExpired):
            pass
