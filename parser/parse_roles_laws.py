import json
import re

def clean_text(s):
    if not s:
        return ""
    s = s.replace('\u200b', '').replace('\ufeff', '').replace('\r', '')
    s = re.sub(r'[ \t]+', ' ', s)
    return s.strip()

def parse_law(raw_text, short_name, subcategory):
    lines = [clean_text(l) for l in raw_text.split('\n') if clean_text(l)]
    articles = []
    current_chapter = ""
    current_article = None
    current_subblock = None
    
    i = 0
    while i < len(lines):
        line = lines[i]
        
        # Chapter detection
        m_chap = re.match(r'^(Глава\s+[IVXLCDM\d]+.*?)$', line, re.IGNORECASE)
        if m_chap:
            current_chapter = m_chap.group(1).strip()
            i += 1
            continue
            
        # Article detection: e.g. "Статья 1. Адвокатская деятельность", "Статья 14.1. Адвокатское объединение"
        m_art = re.match(r'^(Статья\s+(\d+(?:\.\d+)*)\.?\s*(.*?))$', line, re.IGNORECASE)
        if m_art:
            if current_article:
                articles.append(current_article)
            
            full_header = m_art.group(1).strip()
            art_num = m_art.group(2).strip()
            art_title = m_art.group(3).strip()
            
            current_article = {
                "id": f"{short_name}_{art_num}",
                "category": "Законодательная база",
                "subcategory": subcategory,
                "short": short_name,
                "section": "",
                "chapter": current_chapter,
                "number": f"Статья {art_num}",
                "title": art_title,
                "header": full_header,
                "subblocks": [],
                "sanctions": [],
                "notes": [],
                "explanations": [],
                "exceptions": [],
                "raw_text": line
            }
            current_subblock = None
            i += 1
            continue
            
        if current_article is not None:
            current_article["raw_text"] += "\n" + line
            
            m_part = re.match(r'^(ч\.\s*\d+(?:\.\d+)*\.?)\s*(.*)$', line, re.IGNORECASE)
            m_sanction = re.match(r'^(Наказание:|Штраф:)\s*(.*)$', line, re.IGNORECASE)
            m_note = re.match(r'^(Примечание(?:\s+\d+)?(?:\s+к\s+пункту\s+.*?)?:)\s*(.*)$', line, re.IGNORECASE)
            m_exp = re.match(r'^(Пояснение(?:\s+\d+)?:)\s*(.*)$', line, re.IGNORECASE)
            m_exc = re.match(r'^(Исключение(?:\s+\d+)?:)\s*(.*)$', line, re.IGNORECASE)
            
            if m_sanction:
                s_text = line
                if current_subblock is not None:
                    current_subblock["sanctions"].append(s_text)
                else:
                    current_article["sanctions"].append(s_text)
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

def integrate_into_memphis():
    with open("C:/Golub4ikHelper/data/advocate_law.txt", "r", encoding="utf-8") as f:
        adv_raw = f.read()
    with open("C:/Golub4ikHelper/data/prosecutor_law.txt", "r", encoding="utf-8") as f:
        pros_raw = f.read()
        
    adv_articles = parse_law(adv_raw, "ЗОА", "ЗОА")
    pros_articles = parse_law(pros_raw, "ЗОГП", "ЗОГП")
    
    print(f"Parsed {len(adv_articles)} advocate articles")
    print(f"Parsed {len(pros_articles)} prosecutor articles")
    
    with open("C:/Golub4ikHelper/data/memphis.json", "r", encoding="utf-8") as f:
        memphis_data = json.load(f)
        
    # Add to subcategories list if not present
    laws_cat = next(c for c in memphis_data["categories"] if c["name"] == "Законодательная база")
    if "ЗОА" not in laws_cat["subcategories"]:
        laws_cat["subcategories"].append("ЗОА")
    if "ЗОГП" not in laws_cat["subcategories"]:
        laws_cat["subcategories"].append("ЗОГП")
        
    # Remove previous ZOA / ZOGP articles if any
    existing_articles = [a for a in memphis_data["articles"] if a["subcategory"] not in ["ЗОА", "ЗОГП"]]
    existing_articles.extend(adv_articles)
    existing_articles.extend(pros_articles)
    
    memphis_data["articles"] = existing_articles
    
    with open("C:/Golub4ikHelper/data/memphis.json", "w", encoding="utf-8") as f:
        json.dump(memphis_data, f, ensure_ascii=False, indent=2)
        
    print(f"Successfully updated memphis.json! Total articles: {len(existing_articles)}")

if __name__ == "__main__":
    integrate_into_memphis()
