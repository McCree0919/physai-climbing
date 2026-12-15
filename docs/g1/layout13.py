"""Warehouse layout v1 input schema. Units are meters. Z points up, X forward and Y left.

Checks fixed contacts and initial clearance only. Geometry queries determine routes, grips and actions after import.
"""
import hashlib
import json
import math
from pathlib import Path


_CATALOG = Path(__file__).with_name('warehouse_kit.json')
_EPS = 1e-9
_FIELDS = ('version', 'material', 'settled', 'start', 'target', 'boxes')
_BOX_FIELDS = ('id', 'kind', 'center', 'yaw')


def _sizes():
    catalog = json.loads(_CATALOG.read_text(encoding='utf-8-sig'))
    if catalog['materialId'] != 'lowFriction' or catalog['units']['length'] != 'm':
        raise ValueError('Catalog material or length unit does not match layout v1.')
    sizes = {}
    for c in catalog['components']:
        kind = c['id']
        if kind not in ('smallCrate', 'largeCrate'):
            continue
        w, h, d = c['size']
        if (kind in sizes or c['colliders'] != [dict(center=[0, 0, 0], size=c['size'])]
                or not all(math.isfinite(x) and x > 0 for x in (w, h, d))):
            raise ValueError(f'Dimensions or collider for {kind} do not match layout v1.')
        sizes[kind] = (d, w, h)
    if sizes != {'smallCrate': (.5, .5, .5), 'largeCrate': (.75, 1., .75)}:
        raise ValueError('Crate specifications have changed. Check the layout version.')
    return sizes


_SIZES = _sizes()


def _integer(value):
    try:
        return int(value)
    except ValueError:
        raise ValueError('Integer in layout is too large.') from None


def _unique(pairs):
    obj = {}
    for k, v in pairs:
        if k in obj:
            raise ValueError(f'Duplicate JSON field {k!r}. Keep only one entry.')
        obj[k] = v
    return obj


def _fields(obj, names, where):
    if not isinstance(obj, dict):
        raise ValueError(f'{where} must be a JSON object.')
    for k in obj:
        if k not in names:
            raise ValueError(f'Unknown field {k!r} in {where}. Allowed fields are {", ".join(names)}.')
    for k in names:
        if k not in obj:
            raise ValueError(f'Missing field {k} in {where}.')


def _id(value, name):
    if (not isinstance(value, str) or not value or value != value.strip()
            or not value.isprintable()):
        raise ValueError(f'{name} must be nonempty text without leading or trailing spaces or control characters.')
    return value


def _xyz(values, name):
    if not isinstance(values, list) or len(values) != 3:
        raise ValueError(f'{name} must contain three coordinates [x, y, z].')
    xyz = []
    for v in values:
        # A bool is also an int in Python. Reject it before numeric conversion.
        if type(v) not in (int, float) or not -math.inf < v < math.inf:
            raise ValueError(f'Coordinates in {name} must be finite.')
        try:
            x = float(v)
        except OverflowError:
            raise ValueError(f'Coordinates in {name} are out of range.') from None
        if math.ulp(x) > _EPS:
            raise ValueError(f'Coordinates in {name} are too large for accurate contact checks.')
        xyz.append(x if x else 0.)
    return xyz


def _box(obj):
    _fields(obj, _BOX_FIELDS, 'Crate')
    key = _id(obj['id'], 'Crate ID')
    kind, yaw = obj['kind'], obj['yaw']
    if not isinstance(kind, str) or kind not in _SIZES:
        raise ValueError(f'Crate {key} must have kind largeCrate or smallCrate.')
    if type(yaw) not in (int, float) or yaw not in (0, 90, 180, 270):
        raise ValueError(f'Crate {key} yaw must be 0, 90, 180 or 270 degrees.')
    return dict(id=key, kind=kind, center=_xyz(obj['center'], f'Center of crate {key}'), yaw=int(yaw))


def bounds(box):
    """Return world bounds (lo, hi), each an (x, y, z) triple."""
    return _bounds(_box(box))


def _bounds(b):
    x, y, z = _SIZES[b['kind']]
    size = (y, x, z) if b['yaw'] in (90, 270) else (x, y, z)
    return tuple(tuple(c + sign * .5 * length for c, length in zip(b['center'], size))
                 for sign in (-1, 1))


def _overlap(a, b, dimensions=3):
    # Shared faces and edges do not count as overlap.
    return all(min(a[1][k], b[1][k]) - max(a[0][k], b[0][k]) > _EPS
               for k in range(dimensions))


def _geometry(boxes, start):
    x, y, _ = start
    body = ((x-.16, y-.32, 0.), (x+.21, y+.32, 1.30))
    regions = {}
    for box in boxes:
        key = box['id']
        if key in regions:
            raise ValueError(f'Duplicate crate ID {key}. Assign a unique ID to each crate.')
        region = _bounds(box)
        if region[0][2] < -_EPS:
            raise ValueError(f'Crate {key} penetrates the floor. Raise the base.')
        if _overlap(region, body):
            raise ValueError(f'Crate {key} intersects the starting pose. Move the crate or the start.')
        for other, extent in regions.items():
            if _overlap(region, extent):
                raise ValueError(f'Crates {key} and {other} overlap. Move one of them.')
        regions[key] = region

    # Support is order-independent. Strictly decreasing bottom heights ensure
    # that every chain of valid supports reaches the floor.
    for box in boxes:
        key = box['id']
        region = regions[key]
        bottom = region[0][2]
        if bottom <= _EPS:
            continue
        contacts = [r for r in regions.values()
                    if abs(r[1][2]-bottom) <= _EPS and _overlap(region, r, 2)]
        if not contacts:
            raise ValueError(f'Crate {key} is floating. Rest it on the ground or a crate below.')
        if not any(all(lo[k]-_EPS <= box['center'][k] <= hi[k]+_EPS for k in (0, 1))
                   for lo, hi in contacts):
            raise ValueError(f'The base center of crate {key} is unsupported. Move it inward over the supporting crate.')
    return regions


def parse(raw):
    """Validate JSON or a dictionary. Return a normalized layout with independent lists in edit order."""
    if isinstance(raw, str):
        try:
            raw = json.loads(raw, object_pairs_hook=_unique, parse_int=_integer)
        except json.JSONDecodeError as e:
            raise ValueError(f'Invalid layout JSON at line {e.lineno}, column {e.colno}.') from None
        except RecursionError:
            raise ValueError('Layout JSON nesting is too deep.') from None
    _fields(raw, _FIELDS, 'Layout')
    if type(raw['version']) is not int or raw['version'] != 1:
        raise ValueError('Only layout version 1 is supported.')
    if raw['material'] != 'lowFriction':
        raise ValueError('Crate material must be lowFriction.')
    if raw['settled'] is not True:
        raise ValueError('The structure is unstable or unsettled. Check that all crates are at rest.')
    start = _xyz(raw['start'], 'Start position')
    if start[2] != 0:
        raise ValueError('The start must be on the ground at z = 0.')
    target = _id(raw['target'], 'Target')
    if not isinstance(raw['boxes'], list) or not raw['boxes']:
        raise ValueError('The boxes list must contain at least one crate.')
    boxes = [_box(b) for b in raw['boxes']]
    regions = _geometry(boxes, start)
    if target not in regions:
        raise ValueError(f'Target crate {target} does not exist. Choose another target.')
    return dict(version=1, material='lowFriction', settled=True, start=start, target=target, boxes=boxes)


def digest(layout):
    """Hash independently of JSON formatting, key order, crate order and negative zero."""
    normalized = parse(layout)
    normalized['boxes'].sort(key=lambda b: b['id'])
    data = json.dumps(normalized, ensure_ascii=False, sort_keys=True,
                      separators=(',', ':'), allow_nan=False)
    return hashlib.sha256(data.encode('utf8')).hexdigest()
