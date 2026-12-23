#!/usr/bin/env python3
"""Deterministik tedarikçi XML'i üretir. Yalnızca Python 3 standart kütüphanesi gerekir.

  python3 generate_feed.py --out data/feed-1.xml
  python3 generate_feed.py --out data/feed-2.xml --revision 2
  python3 generate_feed.py --out data/small.xml --products 1000

Yanına <out>.summary.json yazar: içe aktarımdan sonra beklenen sayılar.
"""
import argparse, json, os, random

CURRENCIES = ["TRY", "USD", "EUR"]
KINDS = ["Kalem", "Termos", "Defter", "Çanta", "Kupa", "Şapka", "Powerbank", "Ajanda"]
WORDS = ("dayanıklı hafif baskıya uygun günlük kullanım için tasarlanmış mat yüzey "
         "geri dönüştürülmüş malzeme kurumsal hediye şık ürün renk seçeneği kutu").split()
ERRORS = ["missing_name", "negative_price", "bad_stock", "unknown_currency"]


def build(seed, revision, n):
    """n numaralı ürünün içeriği. Kimlik bilgileri revizyondan bağımsızdır."""
    r = random.Random(f"{seed}:{n}")
    p = {
        "code": f"P{n:07d}",
        "name": f"{r.choice(KINDS)} {r.choice(WORDS)} {n}",
        "category": f"C{r.randint(1, 200):03d}",
        "brand": f"B{r.randint(1, 500):03d}",
        "description": " ".join(r.choices(WORDS, k=r.randint(250, 450))),
        "variants": [{"sku": f"P{n:07d}-{k}", "price": f"{r.uniform(5, 2500):.2f}",
                      "currency": r.choice(CURRENCIES), "stock": str(r.randint(0, 500))}
                     for k in range(1, r.randint(1, 5) + 1)],
    }
    if revision > 1:
        c = random.Random(f"{seed}:{n}:rev{revision}")
        if c.random() < 0.10:
            for v in p["variants"]:
                v["price"] = f"{c.uniform(5, 2500):.2f}"
                v["stock"] = str(c.randint(0, 500))
    return p


def corrupt(p, kind):
    v = p["variants"][0]
    if kind == "missing_name":
        p["name"] = ""
    elif kind == "negative_price":
        v["price"] = "-" + v["price"]
    elif kind == "bad_stock":
        v["stock"] = "yok"
    else:
        v["currency"] = "XXX"


def write(f, p):
    f.write(f'  <product code="{p["code"]}">\n    <name>{p["name"]}</name>\n'
            f'    <category>{p["category"]}</category>\n    <brand>{p["brand"]}</brand>\n'
            f'    <description><![CDATA[{p["description"]}]]></description>\n    <variants>\n')
    for v in p["variants"]:
        f.write(f'      <variant sku="{v["sku"]}"><price currency="{v["currency"]}">{v["price"]}'
                f'</price><stock>{v["stock"]}</stock></variant>\n')
    f.write("    </variants>\n  </product>\n")


def main():
    a = argparse.ArgumentParser()
    a.add_argument("--out", required=True)
    a.add_argument("--products", type=int, default=200_000)
    a.add_argument("--revision", type=int, default=1)
    a.add_argument("--seed", type=int, default=42)
    a = a.parse_args()
    if a.products < 1 or a.revision < 1:
        raise SystemExit("--products ve --revision en az 1 olmalı")
    os.makedirs(os.path.dirname(os.path.abspath(a.out)), exist_ok=True)
    total = a.products + (a.products // 100 if a.revision > 1 else 0)
    s = {"records": 0, "invalidRecords": 0, "invalidByKind": dict.fromkeys(ERRORS, 0),
         "duplicateRecords": 0, "distinctValidProducts": 0, "distinctValidVariants": 0}
    ctl = random.Random(f"{a.seed}:control")
    last_valid = None
    with open(a.out, "w", encoding="utf-8", newline="\n") as f:
        f.write('<?xml version="1.0" encoding="utf-8"?>\n<catalog>\n')
        for n in range(1, total + 1):
            p = build(a.seed, a.revision, n)
            roll, kind, dup = ctl.random(), ctl.choice(ERRORS), ctl.random()
            s["records"] += 1
            if roll < 0.005:
                corrupt(p, kind)
                s["invalidRecords"] += 1
                s["invalidByKind"][kind] += 1
            else:
                s["distinctValidProducts"] += 1
                s["distinctValidVariants"] += len(p["variants"])
                last_valid = n
            write(f, p)
            if dup < 0.002 and last_valid:
                # Aynı ürün, farklı fiyat/stok ile tekrar gelir; dosyadaki son geçerli kayıt esastır.
                d = build(a.seed, a.revision, last_valid)
                for v in d["variants"]:
                    v["price"], v["stock"] = "99.90", "77"
                write(f, d)
                s["records"] += 1
                s["duplicateRecords"] += 1
        f.write("</catalog>\n")
    s["fileBytes"] = os.path.getsize(a.out)
    with open(a.out + ".summary.json", "w", encoding="utf-8") as f:
        json.dump(s, f, indent=2)
    print(json.dumps(s, indent=2))


if __name__ == "__main__":
    main()
