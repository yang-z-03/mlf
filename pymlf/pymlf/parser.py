
import lark


grammar = '''
    start: score
    score: system_block+
    system_block: staff_line+ system_break?
    system_break: "//" NEWLINE
    staff_line: staff_header SPACE measure_sequence NEWLINE
    staff_header: "[" STAFF_NAME "]"
    measure_sequence: barline_start measure+
    barline_start: TRIPLE_BAR | DOUBLE_BAR | BAR 
                 | REPEAT_START | REPEAT_START_DOUBLE | REPEAT_START_TRIPLE
                 | REPEAT_END | REPEAT_END_DOUBLE | REPEAT_END_TRIPLE
                 | REPEAT_DOUBLE
    barline_end: TRIPLE_BAR | DOUBLE_BAR | BAR 
                 | REPEAT_START | REPEAT_START_DOUBLE | REPEAT_START_TRIPLE
                 | REPEAT_END | REPEAT_END_DOUBLE | REPEAT_END_TRIPLE
                 | REPEAT_DOUBLE
    measure: measure_content barline_end
    ?measure_content: ((time_signature | timed_content | multi_rest | SPACE)+)?
    time_signature: "(" INT "/" INT ")"
    timed_content: beat+
    ?beat: syllable
         | sustain
         | rest
         | expression
    syllable: TEXT HYPHEN? DOT_SEQ?
    sustain: HYPHEN DOT_SEQ?
    rest: DOT_SEQ
    expression: EXPRESSION
    multi_rest: "{" INT "}"
    
    TRIPLE_BAR: "|||"
    DOUBLE_BAR: "||"
    BAR: "|"
    REPEAT_END: ":|"
    REPEAT_END_DOUBLE: ":||"
    REPEAT_END_TRIPLE: ":|||"
    REPEAT_START: "|:"
    REPEAT_START_DOUBLE: "||:"
    REPEAT_START_TRIPLE: "|||:"
    REPEAT_DOUBLE: ":||:"
    HYPHEN: "-"
    DOT: "."
    DOT_SEQ: DOT+
    TEXT.2: /[A-Za-z=',!;]+/
    INT: /[0-9]+/
    SPACE: " "+
    EXPRESSION: /<[^>\\n]+>/
    STAFF_NAME.1: /[A-Za-z][A-Za-z0-9_]*/
    %import common.NEWLINE
    %import common.WS_INLINE
'''

parser = lark.Lark(
    grammar,
    parser = "lalr",
    propagate_positions = True,
)

from pymlf.transformer import ScoreTransformer
from pymlf.merge import merge_systems_by_staff
from pymlf.matrix import align, display, DisplayScoreMatrix


def parse_staff(lines: list[str]) -> DisplayScoreMatrix:

    construct = '\n'.join(lines) + '\n'

    tree = parser.parse(construct)
    ast = ScoreTransformer().transform(tree)
    merged_staff = merge_systems_by_staff(ast)
    matrix = align(merged_staff)
    displayer = display(matrix)

    return displayer


def parse(string: str) -> tuple[dict, DisplayScoreMatrix]:

    # non-empty lines
    lines = [
        l.strip(' \r\n') for l in string.splitlines(keepends = False) 
        if len(l.strip(' \r\n')) > 0
    ]

    # concatenate \ ended lines
    concat_lines = []
    require_concat = False
    for l in lines:
        if require_concat:
            concat_lines[-1] += (l[:-1] if l.endswith('\\') else l)
        else: concat_lines.append(l)

        if l.endswith('\\'): 
            require_concat = True
        else: require_concat = False
    
    lines = concat_lines

    # remove comments
    lines = [l for l in lines if (not l.startswith('#'))]

    preliminaries = {}
    staff = []

    is_prelim = True
    for l in lines:

        if is_prelim:
            if l == '//':
                is_prelim = False
                continue

        if is_prelim:
            if not ':' in l: raise ValueError(
                f'no key: value pair detected in line: \n -> {l}')
            
            first_colon = l.index(':')
            key = l[:first_colon]
            value = l[first_colon + 1:]
            value = value.strip(' \r\n')
            key = key.strip(' \r\n').lower()
            preliminaries[key] = value
        
        else: staff.append(l)

    return preliminaries, parse_staff(staff)


def parse_json(string: str) -> str:

    required_prelim = {
        'title': '',
        'composer': '',
        'conductor': '',
        'orchestra': '',
        'choral': '',
        'soloist': '',

        'duration': '0:0.0',
        'mlf': '1.0',

        'discograph': '',
        'release': '',
        'track': '',
        'label': '',
        'tag': ''
    }

    prelim, staff = parse(string)
    jsonstr = staff.to_json()

    import json
    for k in list(required_prelim.keys()):
        if k in prelim.keys():
            required_prelim[k] = prelim[k]

    prelimjson = json.dumps(required_prelim)[1:-1]
    return '{' + prelimjson + ', ' + jsonstr[1:]
