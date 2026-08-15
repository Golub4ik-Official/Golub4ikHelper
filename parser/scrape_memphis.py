"""
Парсер законодательной базы и правил сервера Memphis (Majestic RP).
Авторизуется на форуме XenForo и сохраняет структурированные данные в data/memphis.json.
Каждая часть/пункт статьи содержит свои индивидуальные меры пресечения, примечания и пояснения.
"""
import asyncio
import json
import os
import re
import sys
from playwright.async_api import async_playwright

LINKS = [
    # Законодательная база
    {"category": "Законодательная база", "subcategory": "Конституция", "short": "Конституция", "url": "https://forum.majestic-rp.ru/threads/konstitutsiya-shtata-san-andreas.3505193/"},
    {"category": "Законодательная база", "subcategory": "ПК", "short": "ПК", "url": "https://forum.majestic-rp.ru/threads/protsessual-nyi-kodeks-shtata-san-andreas.3505190/"},
    {"category": "Законодательная база", "subcategory": "УК", "short": "УК", "url": "https://forum.majestic-rp.ru/threads/ugolovnyi-kodeks-shtata-san-andreas.3505187/"},
    {"category": "Законодательная база", "subcategory": "АК", "short": "АК", "url": "https://forum.majestic-rp.ru/threads/kodeks-ob-administrativnykh-pravonarusheniyakh-shtata-san-andreas.3505180/"},
    {"category": "Законодательная база", "subcategory": "ТК", "short": "ТК", "url": "https://forum.majestic-rp.ru/threads/trudovoi-kodeks-shtata-san-andreas.3505177/"},
    {"category": "Законодательная база", "subcategory": "ЗОТ", "short": "ЗОТ", "url": "https://forum.majestic-rp.ru/threads/prilozheniye-no1-k-ugolovnomu-kodeksu-shtata-san-andreas-o-zakrytykh-okhranyayemykh-i-osobo-okhranyayemykh-territoriyakh.3505149/"},
    {"category": "Законодательная база", "subcategory": "ДК", "short": "ДК", "url": "https://forum.majestic-rp.ru/threads/dorozhnyi-kodeks-shtata-san-andreas.3505137/"},
    
    # Правила
    {"category": "Правила", "subcategory": "ОПП", "short": "ОПП", "url": "https://forum.majestic-rp.ru/threads/osnovnyye-pravila-proyekta.8036/"},
    {"category": "Правила", "subcategory": "ПГС", "short": "ПГС", "url": "https://forum.majestic-rp.ru/threads/pravila-gosudarstvennykh-organizatsii.8672/"},
    {"category": "Правила", "subcategory": "Рейды", "short": "Рейды", "url": "https://forum.majestic-rp.ru/threads/pravila-reidov.8833/"},
    {"category": "Правила", "subcategory": "ФЗ / AirDrop", "short": "ФЗ/AirDrop", "url": "https://forum.majestic-rp.ru/threads/pravila-napadeniya-oborony-forta-zankudo-ostrova-kaio-periko-postavok-i-pravila-airdrop.3344002/"},
    {"category": "Правила", "subcategory": "Ограбления бизнесов", "short": "Ограбления бизнесов", "url": "https://forum.majestic-rp.ru/threads/pravila-ogrableniya-biznesov.8050/"},
    {"category": "Правила", "subcategory": "Ограбления банков", "short": "Ограбления банков", "url": "https://forum.majestic-rp.ru/threads/pravila-ogrableniya-bankov.299735/"},
    {"category": "Правила", "subcategory": "Кайо-Перико", "short": "Кайо-Перико", "url": "https://forum.majestic-rp.ru/threads/pravila-napadeniya-oborony-ostrova-kaio-periko.645651/"},
    {"category": "Правила", "subcategory": "Поставки", "short": "Поставки", "url": "https://forum.majestic-rp.ru/threads/pravila-perekhvata-postavok.123972/"},
    {"category": "Правила", "subcategory": "Игровые зоны", "short": "Игровые зоны", "url": "https://forum.majestic-rp.ru/threads/pravila-igrovykh-zon.8084/"}
]

def clean_text(s):
    if not s:
        return ""
    s = s.replace('\u200b', '').replace('\ufeff', '').replace('\r', '')
    s = re.sub(r'[ \t]+', ' ', s)
    return s.strip()

def parse_thread_posts(item):
    category = item["category"]
    subcategory = item["subcategory"]
    short_name = item["short"]
    url = item["url"]
    
    articles = []
    current_section = ""
    current_chapter = ""
    
    for post in item.get("posts", []):
        text = clean_text(post["text"])
        lines = [clean_text(l) for l in text.split('\n') if clean_text(l)]
        
        current_article = None
        current_subblock = None
        
        i = 0
        while i < len(lines):
            line = lines[i]
            
            if line.startswith("Изменено:") or line.startswith("Обновление:"):
                i += 1
                continue
                
            if re.match(r'^(РАЗДЕЛ\s+[IVXLCDM\d]+|ОБЩАЯ ЧАСТЬ|ОСОБЕННАЯ ЧАСТЬ|ПОЛОЖЕНИЕ)', line, re.IGNORECASE):
                current_section = line
                i += 1
                continue
            if re.match(r'^(ГЛАВА\s+[IVXLCDM\d]+|ГЛАВА\s+\d+)', line, re.IGNORECASE):
                current_chapter = line
                i += 1
                continue
                
            code_article_match = re.match(r'^(Статья\s+(\d+(?:\.\d+)*)\.?\s*(.*?))$', line, re.IGNORECASE)
            rules_article_match = re.match(r'^(\d+\.\d+(?:\.\d+)*)\s+(.*)$', line)
            
            if code_article_match:
                if current_article:
                    articles.append(current_article)
                full_header = code_article_match.group(1).strip()
                art_num = code_article_match.group(2).strip()
                art_title = code_article_match.group(3).strip()
                current_article = {
                    "id": f"{short_name}_{art_num}",
                    "category": category,
                    "subcategory": subcategory,
                    "short": short_name,
                    "section": current_section,
                    "chapter": current_chapter,
                    "number": f"Статья {art_num}",
                    "title": art_title,
                    "header": full_header,
                    "subblocks": [],
                    "sanctions": [],
                    "notes": [],
                    "explanations": [],
                    "exceptions": [],
                    "raw_text": line,
                    "url": url
                }
                current_subblock = None
                i += 1
                continue
            elif rules_article_match and category == "Правила":
                if current_article:
                    articles.append(current_article)
                rule_num = rules_article_match.group(1).strip()
                rule_content = rules_article_match.group(2).strip()
                
                sanction = ""
                if "|" in rule_content:
                    parts = rule_content.split("|", 1)
                    rule_content = parts[0].strip()
                    sanction = parts[1].strip()
                
                sb = {
                    "type": "text",
                    "prefix": rule_num,
                    "content": rule_content,
                    "sanctions": [sanction] if sanction else [],
                    "notes": [],
                    "explanations": [],
                    "exceptions": []
                }
                
                current_article = {
                    "id": f"{short_name}_{rule_num}",
                    "category": category,
                    "subcategory": subcategory,
                    "short": short_name,
                    "section": current_section,
                    "chapter": current_chapter,
                    "number": rule_num,
                    "title": rule_content[:100] + ("..." if len(rule_content) > 100 else ""),
                    "header": f"Пункт {rule_num}",
                    "subblocks": [sb],
                    "sanctions": [],
                    "notes": [],
                    "explanations": [],
                    "exceptions": [],
                    "raw_text": line,
                    "url": url
                }
                current_subblock = sb
                i += 1
                continue
            
            if current_article is not None:
                current_article["raw_text"] += "\n" + line
                
                # Sanction / punishment
                m_sanc = re.match(r'^(Наказание|Мера пресечения|Санкция)\s*:\s*(.*)', line, re.IGNORECASE)
                m_note = re.match(r'^(Примечание(?:\s+\d+)?)\s*:\s*(.*)', line, re.IGNORECASE)
                m_exp = re.match(r'^(Пояснение(?:\s+\d+)?)\s*:\s*(.*)', line, re.IGNORECASE)
                m_exc = re.match(r'^(Исключение(?:\s+\d+)?)\s*:\s*(.*)', line, re.IGNORECASE)
                m_part = re.match(r'^(ч\.\s*\d+|часть\s*\d+|пункт\s*\d+|\d+\.|\([а-яa-z\d]+\)|[а-яa-z]\))\s*(.*)', line, re.IGNORECASE)
                
                if m_sanc:
                    sanction_text = m_sanc.group(2).strip()
                    if current_subblock is not None:
                        current_subblock["sanctions"].append(sanction_text)
                    else:
                        current_article["sanctions"].append(sanction_text)
                elif m_note:
                    note_obj = {"prefix": m_note.group(1).strip(), "content": m_note.group(2).strip()}
                    if current_subblock is not None:
                        current_subblock["notes"].append(note_obj)
                    else:
                        current_article["notes"].append(note_obj)
                elif m_exp:
                    exp_obj = {"prefix": m_exp.group(1).strip(), "content": m_exp.group(2).strip()}
                    if current_subblock is not None:
                        current_subblock["explanations"].append(exp_obj)
                    else:
                        current_article["explanations"].append(exp_obj)
                elif m_exc:
                    exc_obj = {"prefix": m_exc.group(1).strip(), "content": m_exc.group(2).strip()}
                    if current_subblock is not None:
                        current_subblock["exceptions"].append(exc_obj)
                    else:
                        current_article["exceptions"].append(exc_obj)
                elif m_part:
                    current_subblock = {
                        "type": "part",
                        "prefix": m_part.group(1).strip(),
                        "content": m_part.group(2).strip(),
                        "sanctions": [],
                        "notes": [],
                        "explanations": [],
                        "exceptions": []
                    }
                    current_article["subblocks"].append(current_subblock)
                else:
                    if current_subblock is not None:
                        current_subblock["content"] += " " + line
                    else:
                        if not current_article["title"]:
                            current_article["title"] = line
                        else:
                            # Create a default subblock if none exists
                            current_subblock = {
                                "type": "text",
                                "prefix": "",
                                "content": line,
                                "sanctions": [],
                                "notes": [],
                                "explanations": [],
                                "exceptions": []
                            }
                            current_article["subblocks"].append(current_subblock)
            i += 1
        
        if current_article:
            articles.append(current_article)
            
    return articles

def parse_from_raw():
    raw_path = "C:/Golub4ikHelper/data/raw_memphis.json"
    if not os.path.exists(raw_path):
        return
    with open(raw_path, "r", encoding="utf-8") as f:
        raw_items = json.load(f)
    
    all_articles = []
    for item in raw_items:
        parsed = parse_thread_posts(item)
        all_articles.extend(parsed)
        
    result_payload = {
        "server": "Memphis",
        "version": "1.0",
        "last_updated": "2026-08-15",
        "categories": [
            {
                "name": "Законодательная база",
                "subcategories": ["Все", "Конституция", "ПК", "УК", "АК", "ТК", "ЗОТ", "ДК"]
            },
            {
                "name": "Правила",
                "subcategories": ["Все", "ОПП", "ПГС", "Рейды", "ФЗ / AirDrop", "Ограбления бизнесов", "Ограбления банков", "Кайо-Перико", "Поставки", "Игровые зоны"]
            }
        ],
        "articles": all_articles
    }
    
    with open("C:/Golub4ikHelper/data/memphis.json", "w", encoding="utf-8") as f:
        json.dump(result_payload, f, ensure_ascii=False, indent=2)
        
    print(f"Parsed {len(all_articles)} articles with nested part sanctions!")

if __name__ == "__main__":
    parse_from_raw()
