#!/usr/bin/python3
import json
from pathlib import Path
import sys

state_path = Path(__file__).with_suffix(".json")
state = json.loads(state_path.read_text())
args = sys.argv[1:]
assert args[:4] == ["--json", "--no-input", "--no-color", "--timeout"]
command = args[5:]
selector = "1532:02eb"
identifier = "E-TEST000000000000"
persona = "GameControllerCompatible"
selected_persona = state.get("persona", persona)
profile_id = "1C65FA0C-CA43-477D-8F04-F085806F62CD"
envelope = {"apiVersion": "openjoystickdriver/v1alpha3"}
entry = {"id": identifier, "vendorID": 0x1532, "productID": 0x02eb, "paused": state.get("paused", False)}
published = ((state["session"] == "Active" and not state.get("missingPublication"))
             or state.get("keepPublication", False))
profile = {
    "id": profile_id, "name": state.get("profile", "Tartarus FF14 左摇杆"), "scope": "global",
    "active": True, "controller": "1532:02EB", "bindings": 2,
}
if command == ["status"]:
    print(json.dumps(dict(
        envelope, kind="SystemStatus", service={"state": "Running", "version": "0.6.0-alpha.3"},
        controllers=[entry] if not state.get("duplicate") else [entry, dict(entry, id="OTHER")],
        unboundDevices=[], virtualDevice={"published": [identifier] if published else []},
    )))
elif command == ["controller", "show", selector]:
    print(json.dumps(dict(
        envelope, kind="Controller", session=state["session"], interfaceNumber=0, connection="USB", protocol="XboxXUSB:Wired", **entry,
        publication={"state": "Published" if published else "NotPublished", "target": selected_persona},
        virtual={"profile": selected_persona, "override": selected_persona, "overrideScope": "Model"},
    )))
elif command == ["profile", "list"]:
    if state.get("unreadableProfiles"):
        raise SystemExit(1)
    print(json.dumps(dict(envelope, kind="ProfileList", items=[profile])))
elif command == ["profile", "show", profile_id]:
    axis_pairs = [("RightStickY", "LeftStickX"), ("RightStickX", "LeftStickY")]
    bindings = [
        {"source": {"type": "Axis", "axis": source}, "destination": {"type": "GamepadAxis", "axis": target}}
        for source, target in axis_pairs
    ]
    if state.get("unexpectedAction"):
        bindings[0]["destination"] = {"type": "Key"}
    print(json.dumps(dict(envelope, kind="Profile", profile=profile, document={
        "id": profile_id, "device": {"vendorID": 0x1532, "productID": 0x02eb},
        "outputPolicy": {"physicalInput": "Shared", "virtualGamepad": "Mapped"},
        "bindings": bindings, "chords": [], "sequences": [], "layers": [],
    })))
else:
    state.setdefault("commands", []).append(command)
    if command in (["controller", "suspend", identifier], ["controller", "resume", identifier]):
        state["session"] = "Suspended" if command[1] == "suspend" else "Active"
        if state["session"] == "Active":
            state.pop("missingPublication", None)
        answer = {"controller": identifier, "session": state["session"], "changed": True}
    elif command == ["virtual", "set", "game-controller-compatible", selector]:
        state["persona"] = persona
        answer = {"controller": identifier, "requested": persona}
    else:
        raise ValueError(command)
    state_path.write_text(json.dumps(state))
    print(json.dumps(answer))
