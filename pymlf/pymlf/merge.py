
from dataclasses import dataclass, field
from typing import List, Dict
from pymlf.transformer import Measure, Score


@dataclass
class StaffPart:
    name: str
    measures: List[Measure] = field(default_factory=list)

@dataclass
class ScoreByStaff:
    parts: Dict[str, StaffPart]


def merge_systems_by_staff(score: Score) -> ScoreByStaff:

    parts: Dict[str, StaffPart] = {}
    for system in score.systems:
        for staff in system.staff_lines:

            name = staff.name
            if name not in parts:
                parts[name] = StaffPart(name = name)

            part = parts[name]

            for measure in staff.measures:

                if measure is None:
                    continue

                if not isinstance(measure.items, list):
                    continue

                part.measures.append(measure)

    return ScoreByStaff(parts = parts)