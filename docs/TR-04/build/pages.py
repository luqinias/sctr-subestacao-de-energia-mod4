import json, subprocess, re, sys
pdf = sys.argv[1]
toc = json.load(open('toc.json'))
n = int(re.search(r'Pages:\s+(\d+)', subprocess.run(['pdfinfo', pdf], capture_output=True, text=True).stdout).group(1))
txt = []
for p in range(1, n + 1):
    t = subprocess.run(['pdftotext', '-f', str(p), '-l', str(p), '-layout', pdf, '-'], capture_output=True, text=True).stdout
    txt.append(re.sub(r'\s+', ' ', t))
tocp = next(i for i, t in enumerate(txt) if 'SUMÁRIO' in t)
res = {'__total': n}
for h in toc:
    key = re.sub(r'\s+', ' ', h)
    found = None
    for i in range(tocp + 1, n):
        if key in txt[i]:
            found = i + 1; break
    res[h] = found if found else '?'
json.dump(res, open('pages.json', 'w'), ensure_ascii=False, indent=1)
print(n, [h for h in res if res[h] == '?'])
