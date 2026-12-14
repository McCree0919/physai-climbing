"""仓库布局 v1 的唯一输入协议。单位米，Z 向上，X 向前，Y 向左。

仅检查固定安装时的接触和初始空间。通路、抓点和动作由导入后的几何查询决定。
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
        raise ValueError('仓库目录的材质或长度单位与布局版本 1 不一致。')
    sizes = {}
    for c in catalog['components']:
        kind = c['id']
        if kind not in ('smallCrate', 'largeCrate'):
            continue
        w, h, d = c['size']
        if (kind in sizes or c['colliders'] != [dict(center=[0, 0, 0], size=c['size'])]
                or not all(math.isfinite(x) and x > 0 for x in (w, h, d))):
            raise ValueError(f'仓库目录中 {kind} 的尺寸或碰撞盒不符合布局版本 1。')
        sizes[kind] = (d, w, h)
    if sizes != {'smallCrate': (.5, .5, .5), 'largeCrate': (.75, 1., .75)}:
        raise ValueError('仓库木箱的规格已改变，请核对布局版本。')
    return sizes


_SIZES = _sizes()


def _integer(value):
    try:
        return int(value)
    except ValueError:
        raise ValueError('布局中的整数过大。') from None


def _unique(pairs):
    obj = {}
    for k, v in pairs:
        if k in obj:
            raise ValueError(f'JSON 中的字段 {k!r} 重复。请只保留一项。')
        obj[k] = v
    return obj


def _fields(obj, names, where):
    if not isinstance(obj, dict):
        raise ValueError(f'{where}应为 JSON 对象。')
    for k in obj:
        if k not in names:
            raise ValueError(f'{where}含未知字段 {k!r}。允许的字段为 {", ".join(names)}。')
    for k in names:
        if k not in obj:
            raise ValueError(f'{where}缺少字段 {k}。')


def _id(value, name):
    if (not isinstance(value, str) or not value or value != value.strip()
            or not value.isprintable()):
        raise ValueError(f'{name} 应为非空文字，不能有首尾空格或控制字符。')
    return value


def _xyz(values, name):
    if not isinstance(values, list) or len(values) != 3:
        raise ValueError(f'{name} 应为包含三个数的坐标 [x, y, z]。')
    xyz = []
    for v in values:
        # A bool is also an int in Python. Reject it before numeric conversion.
        if type(v) not in (int, float) or not -math.inf < v < math.inf:
            raise ValueError(f'{name} 的坐标必须为有限数值。')
        try:
            x = float(v)
        except OverflowError:
            raise ValueError(f'{name} 的坐标超出数值范围。') from None
        if math.ulp(x) > _EPS:
            raise ValueError(f'{name} 的坐标过大，无法精确计算接触范围。')
        xyz.append(x if x else 0.)
    return xyz


def _box(obj):
    _fields(obj, _BOX_FIELDS, '木箱')
    key = _id(obj['id'], '木箱 id')
    kind, yaw = obj['kind'], obj['yaw']
    if not isinstance(kind, str) or kind not in _SIZES:
        raise ValueError(f'木箱 {key} 的 kind 只支持 largeCrate 或 smallCrate。')
    if type(yaw) not in (int, float) or yaw not in (0, 90, 180, 270):
        raise ValueError(f'木箱 {key} 的 yaw 只允许 0、90、180 或 270 度。')
    return dict(id=key, kind=kind, center=_xyz(obj['center'], f'木箱 {key} 的 center'), yaw=int(yaw))


def bounds(box):
    """返回世界坐标下的 (lo, hi)，每项为 (x, y, z)。"""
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
            raise ValueError(f'木箱 id {key} 重复。请给每个木箱设置唯一 id。')
        region = _bounds(box)
        if region[0][2] < -_EPS:
            raise ValueError(f'结构失稳。木箱 {key} 穿入地面，请抬高箱底。')
        if _overlap(region, body):
            raise ValueError(f'木箱 {key} 在起点夹住身体。请移动木箱或起点。')
        for other, extent in regions.items():
            if _overlap(region, extent):
                raise ValueError(f'木箱 {key} 与 {other} 重叠。请移开其中一个。')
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
            raise ValueError(f'结构失稳。木箱 {key} 浮空，请让箱底贴合地面或下方箱顶。')
        if not any(all(lo[k]-_EPS <= box['center'][k] <= hi[k]+_EPS for k in (0, 1))
                   for lo, hi in contacts):
            raise ValueError(f'结构失稳。木箱 {key} 的底面中心缺少垂直支撑，请向下方木箱内侧移动。')
    return regions


def parse(raw):
    """验证 JSON 文本或字典，返回不引用输入列表的规范布局，保留编辑顺序。"""
    if isinstance(raw, str):
        try:
            raw = json.loads(raw, object_pairs_hook=_unique, parse_int=_integer)
        except json.JSONDecodeError as e:
            raise ValueError(f'布局 JSON 格式错误。请检查第 {e.lineno} 行第 {e.colno} 列。') from None
        except RecursionError:
            raise ValueError('布局 JSON 嵌套过深。') from None
    _fields(raw, _FIELDS, '布局')
    if type(raw['version']) is not int or raw['version'] != 1:
        raise ValueError('只支持布局版本 1。')
    if raw['material'] != 'lowFriction':
        raise ValueError('仓库木箱的 material 必须为 lowFriction。')
    if raw['settled'] is not True:
        raise ValueError('结构失稳或尚未落定。请先确认所有木箱已放稳。')
    start = _xyz(raw['start'], '起点 start')
    if start[2] != 0:
        raise ValueError('起点应在地面上，start 的 z 必须为 0。')
    target = _id(raw['target'], '目标 target')
    if not isinstance(raw['boxes'], list) or not raw['boxes']:
        raise ValueError('boxes 应为非空列表，请至少放置一个木箱。')
    boxes = [_box(b) for b in raw['boxes']]
    regions = _geometry(boxes, start)
    if target not in regions:
        raise ValueError(f'目标木箱 {target} 不存在。请重新选择目标。')
    return dict(version=1, material='lowFriction', settled=True, start=start, target=target, boxes=boxes)


def digest(layout):
    """同一结构不因 JSON 排版、键顺序、箱子排列或负零而改变哈希。"""
    normalized = parse(layout)
    normalized['boxes'].sort(key=lambda b: b['id'])
    data = json.dumps(normalized, ensure_ascii=False, sort_keys=True,
                      separators=(',', ':'), allow_nan=False)
    return hashlib.sha256(data.encode('utf8')).hexdigest()
