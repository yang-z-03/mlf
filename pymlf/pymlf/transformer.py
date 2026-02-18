
from dataclasses import dataclass, field
from dataclasses_json import dataclass_json
from typing import List, Optional, Union

@dataclass_json
@dataclass
class TimeSignature:
    type: str = field(init = False, default = "timesig")
    numerator: int
    denominator: int

@dataclass
class Expression:
    value: str

@dataclass
class MultiRest:
    measures: int

@dataclass
class Syllable:
    text: str
    hyphen: bool = False
    dots: int = 0

@dataclass
class Sustain:
    dots: int = 0

@dataclass
class Rest:
    dots: int

@dataclass
class Barline:
    text: str

BeatItem = Union[Syllable, Sustain, Rest, Expression]

@dataclass
class Measure:
    barline: Barline
    items: List[Union[
        TimeSignature,
        BeatItem,
        MultiRest
    ]] = field(default_factory=list)

@dataclass
class StaffLine:
    name: str
    measures: List[Measure]

@dataclass
class SystemBlock:
    staff_lines: List[StaffLine]

@dataclass
class Score:
    systems: List[SystemBlock]


from lark import Transformer, Token, v_args


def count_dots(token: Optional[Token]) -> int:
    if token is None:
        return 0
    return len(token.value)


class ScoreTransformer(Transformer):

    def start(self, items):
        return Score(items[0])

    def score(self, items):
        return items

    def system_block(self, items):
        staff_lines = [x for x in items if isinstance(x, StaffLine)]
        return SystemBlock(staff_lines)

    def staff_line(self, items):
        header = items[0]
        measures = items[2]
        return StaffLine(header, measures)

    def staff_header(self, items):
        return str(items[0])
    
    def measure_sequence(self, items):
        return items[1:]

    def measure(self, items):
        if items:
            if isinstance(items[0], list): return Measure(items[1], items[0])
            elif isinstance(items[0], Token): return Measure(items[1], [])
            else: return Measure(items[1], [])
        else: return Measure(None, [])
    
    def measure_content(self, items):
        sequence = []
        for x in items:
            if isinstance(x, Token): continue
            elif isinstance(x, list): sequence += x
            else: sequence.append(x)
        return sequence

    def timed_content(self, items):
        return items

    def beat(self, items):
        return items[0]
    
    @v_args(inline=True)
    def time_signature(self, n, d):
        return TimeSignature(int(n), int(d))
    
    @v_args(inline=True)
    def multi_rest(self, n):
        return MultiRest(int(n))
    
    @v_args(inline=True)
    def expression(self, token):
        return Expression(str(token)[1:-1])

    def syllable(self, items):
        text = str(items[0])

        hyphen = False
        dots = 0

        for item in items[1:]:
            if isinstance(item, Token):
                if item.type == "HYPHEN":
                    hyphen = True
                elif item.type == "DOT_SEQ":
                    dots = len(item.value)

        return Syllable(text, hyphen, dots)
    
    def sustain(self, items):
        dots = 0

        for item in items:
            if isinstance(item, Token) and item.type == "DOT_SEQ":
                dots = len(item.value)

        return Sustain(dots)

    @v_args(inline=True)
    def rest(self, token):
        return Rest(len(token.value))

    def barline_start(self, _):
        return None

    def barline_end(self, bline: Token):
        return Barline(bline[0].value)

    def system_break(self, _):
        return None
