"""Inventory authored UI text; run from checkout root. Heuristic rows are review leads, not proof.
No network, no process launch, no registry reads. Redirect stdout to a report if desired."""
from pathlib import Path
from collections import Counter
import json,re,sys,xml.etree.ElementTree as ET
root=Path(sys.argv[1] if len(sys.argv)>1 else ".").resolve()
base=json.loads((root/"src/App/WelcomeLanguages.json").read_text(encoding="utf-8-sig"))
tags=[x["Tag"] for x in base]
keys=set(base[0]["Strings"])
domains={}; cells=0; errors=[]; caps=[]; candidates=[]; refs=set()
def distinct(pairs):
    out={}
    for k,v in pairs:
        if k in out: raise ValueError(f"duplicate object key {k}")
        out[k]=v
    return out
for x in base:
    if keys!=set(x["Strings"]) or not all(isinstance(s,str) and s.strip() for s in x["Strings"].values()):
        errors.append("incomplete base: "+x["Tag"])
for path in sorted((root/"src/App/Locales").glob("*.json")):
    table=json.loads(path.read_text(encoding="utf-8-sig"),object_pairs_hook=distinct)
    if table["locales"]!=tags:errors.append(str(path)+": not in picker order")
    for k,row in table["strings"].items():
        if k in keys:errors.append("duplicate resource: "+k)
        keys.add(k)
        if len(row)!=len(tags) or not all(isinstance(v,str) and v.strip() for v in row):errors.append("incomplete resource: "+k)
        cells+=len(row)
    domains[path.name]=len(table["strings"])
cut=lambda s:s.split("}")[-1]
human=lambda x:bool(re.search(r"[А-Яа-яЁё]|[a-zA-Z]{2,}",x)) and not x.startswith("{")
for path in sorted({root/"MainWindow.xaml",root/"App.xaml",*(root/"src").rglob("*.xaml")}):
    if not path.exists():continue
    for node in ET.parse(path).iter():
        typ=cut(node.tag)
        attrs={cut(k):v for k,v in node.attrib.items()}
        for name,value in attrs.items():
            if name in {"ShellLocale."+v for v in ("Key","ToolTipKey","AutomationKey","CaptionKey","HelpKey")} and human(value):refs.add(value)
            slot={"Text":"Key","Content":"Key","Labels":"Key","ToolTip":"ToolTipKey","AutomationProperties.Name":"AutomationKey","AutomationProperties.HelpText":"HelpKey"}.get(name)
            if slot and human(value) and not attrs.get("ShellLocale."+slot):
                candidates.append({"file":str(path.relative_to(root)),"type":typ,"id":attrs.get("Name",""),"property":name,"literal":value})
for p in (root/"src").rglob("*.cs"):
    text=p.read_text(encoding="utf-8-sig",errors="replace")
    refs.update(re.findall(r'IslandLocale\.(?:T|F|Text)\(\s*"([^"]+)"\s*,',text))
    for n,line in enumerate(text.splitlines(),1):
        # Deliberately keep this separate from XML counts. Source status/error text can be
        # assembled asynchronously; raw C# scan cannot classify logs, protocols or authored lyrics.
        if "IslandLocale." not in line and re.search(r'"[^"\n]*[А-Яа-яЁё]',line) and re.search(r'\.Text\s*=|\.Content\s*=|\.ToolTip\s*=|Notify\(|MessageBox\.Show\(|AutomationProperties\.Set',line):
            caps.append({"file":str(p.relative_to(root)),"line":n,"code":line.strip()[:360]})
print(json.dumps({"locales":tags,"base_keys":len(base[0]["Strings"]),"extended_domains":domains,"packaged_cells":len(tags)*len(base[0]["Strings"])+cells,
    "direct_references":len(refs),"missing_explicit_keys":sorted(refs-keys),"catalog_errors":errors,
    "note":"Unannotated XML/routine literals can include already localized runtime controls, technical strings and example content. Inspect before changing.",
    "xaml_literals_for_review":candidates,"cs_ui_for_review":caps},ensure_ascii=False,indent=2))
sys.exit(int(bool(errors or refs-keys)))
