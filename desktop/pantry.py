"""Build a local reference index, not a claim about the game cooking validator."""
from pathlib import Path
import json
import re

ROOT = Path(__file__).resolve().parents[1]


def make_index():
    def load(file):
        return json.loads((ROOT / file).read_text(encoding="utf-8-sig"))

    icons = load("icons/manifest.json")["by_config"]
    grades = load("state/quality_by_config.json")
    names = load("state/terrain_names.json")["official_names_by_config"]
    items = []

    def add(cid, name, groups, grade="", hint="", icon=None):
        filename = icon or icons.get(str(cid), "")
        if filename and not (ROOT / "icons" / filename).is_file():
            raise FileNotFoundError(filename)
        items.append(dict(Name=name, File=filename, Grade=grade, Hint=hint, Tags=groups.split()))

    # A species is only a candidate based on its habitat and name. Keep
    # lobster and shrimp separate; do not include insects or decorative objects.
    for entry in load("state/codex_catalog.json")["entries"]:
        name, area = entry["name"], entry["spawn_area"]
        if entry["category"] == "fish":
            tags = "鱼 荤菜 " + ("海鱼 海鲜" if area == "海岸" else "淡水鱼")
        elif entry["category"] == "coast":
            kind = next((tag for pattern, tag in [("龙虾", "龙虾"), ("虾", "虾"), ("蟹", "蟹"),
                         ("海胆", "海胆"), ("贝|蛤|螺|鲍|蛏", "贝类")] if re.search(pattern, name)), None)
            if not kind:
                continue
            tags = kind + " 海鲜 荤菜"
        else:
            continue
        add(entry["config_id"], name, tags, entry["quality"], area, entry["icon"])

    # Each crop series contains five forms. Use the quality table rather than
    # assuming that a color word in the name indicates recipe rarity.
    crops = [(30214,"小麦","谷物"),(120026,"稻米","谷物"),(30219,"番茄","蔬菜 红色蔬菜"),
             (30260,"百香果","水果"),(120007,"甜瓜","水果 绿色水果"),(120039,"土豆","蔬菜 黄色蔬菜"),
             (120053,"菠萝","水果 黄色水果"),(120067,"卷心菜","蔬菜 绿色蔬菜"),(120081,"辣椒","蔬菜 红色蔬菜"),
             (120095,"玉米","蔬菜 黄色蔬菜"),(120109,"草莓","水果 红色水果"),(120123,"黄瓜","蔬菜 绿色蔬菜"),
             (120137,"胡萝卜","蔬菜"),(120151,"茄子","蔬菜"),(120165,"大蒜","蔬菜"),
             (120179,"火龙果","水果 红色水果"),(120207,"蓝莓","水果 蓝色水果")]
    for first, crop, tags in crops:
        for i, form in enumerate(("瘦弱", "一般", "异形", "巨型", "奇特")):
            cid = str(first+i)
            add(cid, names.get(cid) or form+crop, crop+" "+tags+" 素菜", grades.get(cid,""), crop)

    for cid, name, tags in [(30161,"苹果","水果 红色水果 素菜"),(30169,"李子","水果 素菜"),
                            (30265,"牛油果","水果 绿色水果 素菜"),(30266,"芒果","水果 黄色水果 素菜"),
                            (30267,"仙人掌果","水果 素菜"),(30268,"竹笋","蔬菜 素菜"),
                            (2000050,"肉","荤菜"),(2000051,"蛋","荤菜"),(2000052,"奶","")]:
        add(cid, name, name+" "+tags, grades.get(str(cid),""))
    # Some legacy mushroom thumbnails actually point at spores. Do not label
    # those seed icons as the finished mushroom.
    for cid, name in [(50130,"半圆形菌"),(50131,"半球形菌"),(50132,"扁平形菌")]:
        add(cid, name, "蘑菇 素菜", grades.get(str(cid),""), "菌类", icons["50131"])
    flowers = {56202:"黑绒百合",56205:"蓝紫雏菊",56208:"黑绒月季",56211:"艳紫小丽花",
               56212:"奶桃小丽花",56215:"绯粉风铃草",56219:"烟叶紫罗兰",56224:"淡粉向日葵",
               56227:"赤霞帝王花",56230:"青绿朱顶红",56233:"瑶蓝百子莲",56234:"黑绒百子莲",
               56237:"黄白美人蕉",56241:"奶桃大花马齿苋",56246:"浅蓝冰凌花",56250:"浅蓝矮牵牛"}
    for cid, filename in icons.items():
        if "FlowerRes" in filename:
            name = names.get(cid) or flowers.get(int(cid))
            if name:
                add(cid, name, "鲜花 素菜", grades.get(cid,""), "鲜花")
    return items


if __name__ == "__main__":
    print(len(make_index()))
