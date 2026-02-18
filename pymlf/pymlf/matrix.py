
from dataclasses import dataclass
from typing import Dict, List
from pymlf.transformer import Measure, MultiRest
from pymlf.merge import StaffPart, ScoreByStaff
from pymlf.transformer import Syllable, Sustain, Rest, TimeSignature, Expression, Barline


@dataclass
class MeasureSlot:
    index: int
    staves: Dict[str, Measure]

@dataclass
class ScoreMatrix:
    measures: List[MeasureSlot]
    staff_names: List[str]


def expand_multirests(part: StaffPart) -> StaffPart:

    expanded: List[Measure] = []
    for measure in part.measures:

        if not measure.items:
            expanded.append(measure)
            continue
        
        has_multirest = False
        except_multirest = []
        multir = None
        for item in measure.items:
            if isinstance(item, MultiRest):
                multir = item
                has_multirest = True
            else: except_multirest.append(item)

        if has_multirest:
            mr = multir
            assert mr is not None
            for i in range(mr.measures):
                barline = Barline('|')
                if i == mr.measures - 1: barline = measure.barline

                if i == 0: expanded.append(Measure(barline, items = except_multirest))
                else: expanded.append(Measure(barline, items = []))

        else: expanded.append(measure)

    return StaffPart(name = part.name, measures = expanded)


def expand_all_parts(score_by_staff: ScoreByStaff) -> ScoreByStaff:

    new_parts = {}
    for name, part in score_by_staff.parts.items():
        new_parts[name] = expand_multirests(part)
    return ScoreByStaff(parts=new_parts)


def build_score_matrix(score_by_staff: ScoreByStaff) -> ScoreMatrix:

    staff_names = list(score_by_staff.parts.keys())
    total_measures = len(next(iter(score_by_staff.parts.values())).measures)
    matrix: List[MeasureSlot] = []

    for i in range(total_measures):

        slot = {}
        for name in staff_names:
            part = score_by_staff.parts[name]
            if i < len(part.measures): slot[name] = part.measures[i]
            else: slot[name] = Measure(Barline('|'), items=[])

        matrix.append(MeasureSlot(index = i + 1, staves = slot))

    return ScoreMatrix(
        measures = matrix,
        staff_names = staff_names,
    )


def align(score_by_staff: ScoreByStaff) -> ScoreMatrix:

    expanded = expand_all_parts(score_by_staff)
    matrix = build_score_matrix(expanded)
    return matrix


def get_element_fraction(x):
    
    if isinstance(x, Syllable):
        return x.dots
    
    elif isinstance(x, Sustain):
        return x.dots
    
    elif isinstance(x, Rest):
        return x.dots - 1
    
    else: return 0

def get_bar_fraction(slot: MeasureSlot):

    bfrac = 0
    for k in slot.staves.keys():
        measure = slot.staves[k]
        max_frac = 0
        for i in measure.items:
            frac = get_element_fraction(i)
            if frac > max_frac: max_frac = frac
        
        if max_frac > bfrac:
            bfrac = max_frac
        
    return bfrac

def get_relative_length(x, frac):
    
    if isinstance(x, Syllable):
        return 2 ** (frac - x.dots)
    
    elif isinstance(x, Sustain):
        return 2 ** (frac - x.dots)
    
    elif isinstance(x, Rest):
        return 2 ** (frac - x.dots + 1)
    
    else: return 0

from dataclasses import dataclass, field
from dataclasses_json import dataclass_json

@dataclass_json
@dataclass
class DisplayElement:
    type: str = field(init = False)
    denominator: int
    position: int
    duration: int

@dataclass_json
@dataclass
class DisplayMeasure(DisplayElement):
    type: str = field(init = False, default = "measure")
    time_signature: TimeSignature
    barline: Barline
    items: dict[str, DisplayElement]
    index: int

@dataclass_json
@dataclass
class DisplayExpression(DisplayElement):
    type: str = field(init = False, default = "expression")
    text: str

@dataclass_json
@dataclass
class DisplaySyllable(DisplayElement):
    type: str = field(init = False, default = "syllable")
    text: str
    hyphen: bool

@dataclass_json
@dataclass
class DisplaySustain(DisplayElement):
    type: str = field(init = False, default = "sustain")

@dataclass_json
@dataclass
class DisplayRest(DisplayElement):
    type: str = field(init = False, default = "rest")

@dataclass_json
@dataclass
class DisplayScoreMatrix:
    measures: list[DisplayMeasure]
    staff_names: list[str]

def is_global_expression(expr: Expression):

    if expr.value.lower() in [
        # reserved keywords
        'a tempo', 'grave', 'largo', 'lento', 'adagio', 'larghetto',
        'moderato', 'allegretto', 'allegro', 'vivace', 'presto', 'prestissimo'
    ]:
        return True
    
    if expr.value.endswith('!'): return True
    if expr.value.endswith('bpm'): return True
    if expr.value.endswith('mm'): return True
    if expr.value.startswith('tempo:'): return True
    return False

def display(sm: ScoreMatrix):
    
    default_ts = TimeSignature(4, 4)
    mslots: list[DisplayMeasure] = []

    for measure_slot in sm.measures:
        
        require_timesig = False
        if measure_slot.index == 1: require_timesig = True
        fraction = get_bar_fraction(measure_slot)
        staff = { '.global': [] }
        global_expression = staff['.global']
        barline = None

        for kstave in measure_slot.staves.keys():
            stave = measure_slot.staves[kstave]
            barline = stave.barline

            elements: list[DisplayElement] = []
            expression_elements: list[DisplayExpression] = []

            nom: int = 0
            denom: int = default_ts.denominator * (2 ** fraction)
            prev_syllable: DisplayElement = None

            for item in stave.items:

                if isinstance(item, TimeSignature):
                    if (item.denominator != default_ts.denominator) or \
                        (item.numerator != default_ts.numerator):
                        require_timesig = True
                    default_ts = item
                    denom = default_ts.denominator * (2 ** fraction)
                
                elif isinstance(item, Syllable):
                    elements.append(DisplaySyllable(
                        denominator = denom,
                        position = nom,
                        duration = get_relative_length(item, fraction),
                        text = item.text,
                        hyphen = item.hyphen
                    ))

                    prev_syllable = elements[-1]
                    nom += prev_syllable.duration
                
                elif isinstance(item, Sustain):
                    
                    if isinstance(prev_syllable, DisplaySyllable) or \
                        isinstance(prev_syllable, DisplaySustain):
                        prev_syllable.duration += get_relative_length(item, fraction)
                        nom += get_relative_length(item, fraction)
                    
                    else:
                        elements.append(DisplaySustain(
                            denominator = denom,
                            position = nom,
                            duration = get_relative_length(item, fraction)
                        ))

                        prev_syllable = elements[-1]
                        nom += elements[-1].duration
                
                elif isinstance(item, Rest):

                    if isinstance(prev_syllable, DisplayRest):
                        prev_syllable.duration += get_relative_length(item, fraction)
                        nom += get_relative_length(item, fraction)
                    
                    else:
                        elements.append(DisplayRest(
                            denominator = denom,
                            position = nom,
                            duration = get_relative_length(item, fraction)
                        ))

                        prev_syllable = elements[-1]
                        nom += elements[-1].duration

                elif isinstance(item, Expression):
                    
                    if is_global_expression(item):
                        prev_expression = None
                        if len(global_expression) > 0:
                            prev_expression = global_expression[-1]
    
                        global_expression.append(DisplayExpression(
                            denominator = denom,
                            position = nom,
                            duration = denom - nom,
                            text = item.value
                        ))
    
                        if isinstance(prev_expression, DisplayExpression):
                            prev_expression.duration = nom - prev_expression.position

                    else:
                        prev_expression = None
                        if len(expression_elements) > 0:
                            prev_expression = expression_elements[-1]

                        expression_elements.append(DisplayExpression(
                            denominator = denom,
                            position = nom,
                            duration = denom - nom,
                            text = item.value
                        ))

                        if isinstance(prev_expression, DisplayExpression):
                            prev_expression.duration = nom - prev_expression.position
            
            staff[kstave] = elements
            staff['.' + kstave] = expression_elements
        
        measure = DisplayMeasure(
            denominator = default_ts.denominator * (2 ** fraction),
            position = 0,
            duration = default_ts.denominator * (2 ** fraction),
            time_signature = default_ts,
            barline = barline,
            items = staff,
            index = measure_slot.index
        )

        if require_timesig: mslots.append(default_ts)
        mslots.append(measure)
    
    return DisplayScoreMatrix(
        measures = mslots,
        staff_names = sm.staff_names
    )
