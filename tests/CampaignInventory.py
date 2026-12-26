"""Read-only inventory of local ER2 2.1.2 mission metadata for the simulator.

The input is a .NET binary record stream. Read only the recognized fields,
never deserialize an object, load an assembly or execute mission scripts.
"""
from collections import Counter
from io import BytesIO
from pathlib import Path
from struct import unpack


PROJECT = Path(__file__).resolve().parents[1]
MISSIONS = PROJECT.parents[1] / "Easy Red 2_Data" / "StreamingAssets" / "Missions"
OUTPUT = PROJECT / "obj" / "CampaignInventory.tsv"


def check(condition, message):
    if not condition:
        raise ValueError(message)


class Reader(BytesIO):
    def take(self, size):
        data = self.read(size)
        check(len(data) == size, "truncated record")
        return data

    def int32(self):
        return unpack("<i", self.take(4))[0]

    def string(self):
        # BinaryWriter prefixes UTF-8 strings with a 7-bit encoded byte count.
        count = 0
        for shift in (0, 7, 14):
            byte = self.take(1)[0]
            count |= (byte & 127) << shift
            if byte < 128:
                return self.take(count).decode("utf-8")
        raise ValueError("oversized string")

    def schema(self, object_id, name):
        check(self.take(1) == b"\x05" and self.int32() == object_id and
              self.string() == name, f"unexpected {name} record")
        count = self.int32()
        check(1 <= count <= 100, "unexpected field count")
        fields = [self.string() for _ in range(count)]
        kinds = self.take(count)
        for kind in kinds:
            if kind in (0, 7):
                self.take(1)
            elif kind in (3, 4):
                self.string()
                if kind == 4:
                    self.int32()
            else:
                check(kind in (1, 2, 5, 6), "unrecognized binary type")
        check(self.int32() == 2, "unexpected library reference")
        return fields

    def reference(self):
        check(self.take(1) == b"\x09", "expected member reference")
        return self.int32()

    def text_value(self, strings):
        kind = self.take(1)[0]
        if kind == 10:  # ObjectNull
            return ""
        check(kind in (6, 9), "unexpected string record")
        index = self.int32()
        if kind == 6:  # BinaryObjectString
            strings[index] = self.string()
        check(index in strings, "unknown string reference")
        return strings[index]


def objective_counts(data, phases):
    # The three serialized lists for each phase reuse the first set of
    # schemas. Read the objective list sizes only, never the object payload.
    tag = b"MissionEditorBattleData.MissionEditorPhaseObjectiveArea[]"
    check(data.count(tag) == 1, "missing or ambiguous objective list schema")
    start = data.index(tag)
    schema = data.rindex(b"System.Collections.Generic.List", 0, start) - 7
    first = start + len(tag) + 6
    check(data[schema] == 4 and data[first] == 9, "unexpected list layout")
    type_id = data[schema+1:schema+5]
    counts = [unpack("<i", data[first+5:first+9])[0]]
    for i in range(phases - 1):
        pos = first + 13 + (i * 3 + 2) * 22
        check(data[pos] == 1 and data[pos+5:pos+9] == type_id and data[pos+9] == 9,
              "unexpected phase objective list")
        counts.append(unpack("<i", data[pos+14:pos+18])[0])
    check(all(0 <= count <= 256 for count in counts), "invalid objective count")
    return ",".join(map(str, counts))


def extract(path):
    with path.open("rb") as stream:
        data = stream.read(1_048_577)
    check(len(data) <= 1_048_576 and data.endswith(b"\x0b"), "unexpected file size or trailer")
    reader = Reader(data)
    check(reader.take(1) == b"\x00" and reader.int32() == 1, "unexpected stream header")
    reader.take(12)
    check(reader.take(1) == b"\x0c" and reader.int32() == 2 and
          reader.string().startswith("Assembly-CSharp,"), "unexpected library")
    fields = reader.schema(1, "MissionEditorBattleData.MissionEditorBattle")
    check(fields[:9] == ["saved_on_editor_version", "battleData", "musicID", "ambientSoundID",
                         "startPhase", "vphases", "placed_objects", "displayIntro", "invadersIsAllies"],
          "unrecognized mission format")
    strings = {}
    reader.int32()
    battle = reader.reference()
    reader.int32()
    reader.text_value(strings)
    start = reader.int32()
    phase_list = reader.reference()
    reader.reference()
    reader.take(2)
    for field in fields[9:]:
        if field in ("forcedInvadersFaction", "forcedDefendersFaction", "fileNameID"):
            value = reader.text_value(strings)
            if field == "fileNameID":
                check(value == path.stem, f"file ID mismatch: {value!r}")
        elif field == "customSquads":
            reader.reference()
        elif field == "ownerID":
            reader.take(8)
        elif field == "publishedFileID":
            reader.take(4)
        elif field == "is_downloaded":
            reader.take(1)
        else:
            raise ValueError(f"unexpected field {field}")
    battle_fields = reader.schema(battle, "BattleData")
    check(battle_fields[0] == "battle_id" and "gameMode" in battle_fields, "missing battle fields")
    battle_id = reader.text_value(strings)

    # Find the unique enum value and the generic phase list metadata, without
    # reading unrelated battle objects or interpreting arbitrary nested types.
    enum = b"\x08GameMode\x01\0\0\0\x07value__\0\x08\x02\0\0\0"
    phase_type = b"\x06_items\x05_size\x08_version\x04\0\0,MissionEditorBattleData.MissionEditorPhase[]\x02\0\0\0\x08\x08"
    check(data.count(enum) == data.count(phase_type) == 1, "ambiguous mode or phase metadata")
    reader.seek(data.index(enum, reader.tell()) + len(enum))
    mode = reader.int32()
    list_header = b"\x04" + phase_list.to_bytes(4, "little") + b"\x97\x01System.Collections.Generic.List`1[[MissionEditorBattleData.MissionEditorPhase,"
    reader.seek(data.index(phase_type, data.index(list_header, reader.tell())) + len(phase_type))
    reader.reference()
    phases = reader.int32()
    check(mode in (1, 2, 3) and 0 <= start < phases <= 256, "invalid mode or phase count")
    scripted = any(p.is_file() and p.stat().st_size for p in (path.parent / "scripts").rglob("*"))
    folder = path.parent.relative_to(MISSIONS).as_posix()
    check(not any(c in folder + battle_id for c in "\t\r\n"), "invalid TSV field")
    return folder, battle_id, mode, phases, start, int(scripted), objective_counts(data, phases)


def main():
    rows = []
    for path in sorted(MISSIONS.rglob("*.mer2")):
        try:
            rows.append(extract(path))
        except ValueError as error:
            raise ValueError(f"{path.name}: {error}") from error
    check(rows, "no mission files found")
    OUTPUT.parent.mkdir(exist_ok=True)
    OUTPUT.write_text("".join("\t".join(map(str, row)) + "\n" for row in rows), encoding="utf-8")
    print(f"{len(rows)} definitions, {sum('/' not in r[0] for r in rows)} top-level")
    print("Mode, nonempty scripts, multi-phase:", Counter((r[2], r[5], r[3] > 1) for r in rows))
    print("Starting phases:", Counter(r[4] for r in rows))
    print("Nested definitions or empty IDs:", [r[0] for r in rows if "/" in r[0] or not r[1]])


if __name__ == "__main__":
    main()
