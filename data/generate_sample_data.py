# -*- coding: utf-8 -*-
"""
Fariyad Setu - generates the SAMPLE master data for Step 1.

Run once:   python data/generate_sample_data.py

It writes (overwriting!):
    data/taxonomy.json          categories + sub-categories (gu/en, default priority)
    data/sla.csv                routing rules: sub-category -> level + branch + SLA days + priority
    data/keywords.json          Gujarati + Romanised keywords, and the P1 safety-word overrides
    data/masters/branches.csv
    data/masters/jurisdictions.csv
    data/masters/officers.csv
    data/masters/holidays_2026.csv

Keeping one source here is deliberate: every sub-category is guaranteed to have a routing
rule AND keywords, which data/validate.py then re-checks.

IMPORTANT - nothing here is real Botad data.
Villages, Gram Panchayats, officers and phone numbers are placeholders marked is_sample=true.
Coordinates are approximate taluka centres. Replace them with the LGD village directory and
the branch/officer list from the DDO office before any real use. See docs/open-questions.md.
"""
import csv
import json
import os
import random

HERE = os.path.dirname(os.path.abspath(__file__))
MASTERS = os.path.join(HERE, "masters")
VERSION = "2026-11-12-sample"

P1, P2, P3 = "P1", "P2", "P3"

# ---------------------------------------------------------------------------
# 1. Taxonomy + routing + keywords, all keyed by sub-category code.
#    tuple: (code, name_gu, name_en, priority, level, branch, sla_days, gu_keywords, roman_keywords)
#    level: GramPanchayat | Taluka | District | External
# ---------------------------------------------------------------------------
CATEGORIES = [
    {
        "code": "water", "name_gu": "પાણી પુરવઠો", "name_en": "Water supply",
        "icon": "water-drop", "default_priority": P2,
        "subs": [
            ("water_no_supply", "પીવાનું પાણી આવતું નથી", "Drinking water not supplied", P1,
             "GramPanchayat", "water_supply", 2,
             ["પાણી નથી આવતું", "પાણી આવતું નથી", "પીવાનું પાણી", "નળમાં પાણી નથી", "પાણી બંધ", "પાણી મળતું નથી"],
             ["pani nathi", "pani nathi aavtu", "paani nathi avtu", "nal ma pani nathi", "pani band"]),
            ("water_pipeline_leak", "પાઇપલાઇન લીકેજ", "Pipeline leakage", P2,
             "GramPanchayat", "water_supply", 3,
             ["પાઇપ લાઇન લીકેજ", "પાઇપ ફાટી", "પાણી લીક થાય", "લાઇન તૂટી"],
             ["pipeline leakage", "pipe fati", "pani leak", "line tuti"]),
            ("water_contaminated", "દૂષિત / ગંદું પાણી", "Contaminated drinking water", P1,
             "GramPanchayat", "water_supply", 2,
             ["ગંદુ પાણી", "દૂષિત પાણી", "પાણીમાં કચરો", "પાણી પીવા લાયક નથી", "પાણીમાંથી વાસ"],
             ["gandu pani", "dushit pani", "ganda pani", "pani ma kachro"]),
            ("water_handpump_repair", "હેન્ડપંપ ખરાબ", "Hand-pump repair", P2,
             "GramPanchayat", "water_supply", 5,
             ["હેન્ડપંપ ખરાબ", "હેન્ડપંપ બંધ", "હેન્ડ પંપ રિપેર"],
             ["handpump kharab", "hand pump band", "handpump repair"]),
            ("water_new_connection", "નવું નળ જોડાણ", "New water connection", P3,
             "GramPanchayat", "water_supply", 15,
             ["નવું નળ જોડાણ", "નળ કનેક્શન જોઈએ", "નવું કનેક્શન"],
             ["navu nal jodan", "nal connection", "new connection"]),
            ("water_tanker", "ટેન્કરની માગણી", "Water tanker demand", P2,
             "Taluka", "water_supply", 3,
             ["ટેન્કર મોકલો", "ટેન્કરની માગણી", "પાણીનું ટેન્કર"],
             ["tanker moklo", "tanker ni magni", "pani tanker"]),
        ],
    },
    {
        "code": "roads", "name_gu": "રસ્તા", "name_en": "Roads",
        "icon": "road", "default_priority": P3,
        "subs": [
            ("road_damaged", "ગામનો રસ્તો તૂટેલો", "Village road damaged", P3,
             "Taluka", "construction", 15,
             ["રસ્તો તૂટી ગયો", "રસ્તો ખરાબ", "રોડ તૂટેલો", "રસ્તાની હાલત ખરાબ"],
             ["rasto tuti gayo", "rasto kharab", "road kharab", "road tutelo"]),
            ("road_potholes", "રસ્તામાં ખાડા", "Potholes in the road", P3,
             "Taluka", "construction", 15,
             ["રસ્તામાં ખાડા", "ખાડા પડ્યા", "મોટા ખાડા"],
             ["rasta ma khada", "khada padya", "pothole"]),
            ("road_new_demand", "નવા રસ્તાની માગણી", "New road demand", P3,
             "Taluka", "construction", 30,
             ["નવો રસ્તો જોઈએ", "રસ્તાની માગણી", "પાકો રસ્તો"],
             ["navo rasto", "rasta ni magni", "pako rasto"]),
            ("road_waterlogging", "રસ્તા પર પાણી ભરાય છે", "Waterlogging on the road", P2,
             "GramPanchayat", "panchayat", 5,
             ["રસ્તા પર પાણી ભરાય", "પાણી ભરાઈ ગયું", "વરસાદનું પાણી ભરાય"],
             ["rasta par pani bharay", "pani bharai gayu", "water bharay"]),
        ],
    },
    {
        "code": "sanitation", "name_gu": "સફાઈ અને ગટર", "name_en": "Sanitation and drainage",
        "icon": "broom", "default_priority": P2,
        "subs": [
            ("san_garbage", "કચરો ઉપાડાતો નથી", "Garbage not cleared", P2,
             "GramPanchayat", "sanitation", 3,
             ["કચરો ઉપાડાતો નથી", "કચરાના ઢગલા", "સફાઈ થતી નથી", "ગંદકી"],
             ["kachro upadato nathi", "kachra na dhagla", "safai thati nathi", "gandaki"]),
            ("san_drainage_block", "ગટર જામ / ઉભરાય છે", "Drainage blocked or overflowing", P2,
             "GramPanchayat", "sanitation", 3,
             ["ગટર જામ", "ગટર ઉભરાય", "ગટરનું પાણી બહાર", "નાળું બંધ"],
             ["gutter jam", "gatar ubhray", "gutter overflow", "nalu band"]),
            ("san_sewage_near_school", "શાળા પાસે ગંદું પાણી", "Sewage near a school", P1,
             "GramPanchayat", "sanitation", 2,
             ["શાળા પાસે ગટર", "સ્કૂલ પાસે ગંદું પાણી", "શાળા પાસે ગંદકી",
              "શાળાની બાજુમાં ગટર", "શાળા નજીક ગટર", "સ્કૂલની બાજુમાં ગટર"],
             ["shala pase gutter", "school pase gandu pani", "shala pase gandaki", "shala ni bajuma gutter"]),
            ("san_public_toilet", "જાહેર શૌચાલયની સફાઈ", "Public toilet cleanliness", P3,
             "GramPanchayat", "sanitation", 5,
             ["જાહેર શૌચાલય ગંદું", "સંડાસ સફાઈ", "શૌચાલય બંધ"],
             ["jaher shauchalay gandu", "sandas safai", "toilet gandu"]),
        ],
    },
    {
        "code": "electricity", "name_gu": "વીજળી", "name_en": "Electricity",
        "icon": "bolt", "default_priority": P2,
        "subs": [
            ("elec_wire_fallen", "વીજ વાયર તૂટીને પડ્યો", "Fallen electric wire", P1,
             "External", "electricity_ext", 1,
             ["વાયર તૂટીને પડ્યો", "વીજ વાયર પડ્યો", "લાઇટનો વાયર લટકે", "કરંટ લાગે તેવો વાયર"],
             ["wire tutine padyo", "vij wire padyo", "wire latke", "current lage"]),
            ("elec_streetlight", "સ્ટ્રીટ લાઇટ બંધ", "Street light not working", P3,
             "GramPanchayat", "panchayat", 5,
             ["સ્ટ્રીટ લાઇટ બંધ", "શેરીની લાઇટ બંધ", "લાઇટ ચાલુ થતી નથી", "થાંભલાની લાઇટ"],
             ["street light band", "sheri ni light band", "light chalu thati nathi"]),
            ("elec_no_power", "વીજ પુરવઠો બંધ", "Power supply down", P2,
             "External", "electricity_ext", 2,
             ["લાઇટ નથી", "વીજળી બંધ", "પાવર કટ", "વીજ પુરવઠો બંધ"],
             ["light nathi", "vijli band", "power cut", "light band"]),
            ("elec_transformer", "ટ્રાન્સફોર્મર ખરાબ", "Transformer failure", P2,
             "External", "electricity_ext", 3,
             ["ટ્રાન્સફોર્મર બળી ગયું", "ટીસી ખરાબ", "ટ્રાન્સફોર્મર ખરાબ"],
             ["transformer bali gayu", "tc kharab", "transformer kharab"]),
            ("elec_new_connection", "નવું વીજ જોડાણ", "New electricity connection", P3,
             "External", "electricity_ext", 30,
             ["નવું વીજ જોડાણ", "લાઇટનું કનેક્શન જોઈએ"],
             ["navu vij jodan", "light connection joie"]),
        ],
    },
    {
        "code": "pension", "name_gu": "પેન્શન અને સહાય", "name_en": "Pension and assistance",
        "icon": "hand-coins", "default_priority": P2,
        "subs": [
            ("pen_oldage", "વૃદ્ધ પેન્શન મળતું નથી", "Old-age pension not received", P2,
             "District", "social_justice", 21,
             ["વૃદ્ધ પેન્શન", "ઘડપણ પેન્શન નથી આવ્યું", "પેન્શન બંધ"],
             ["vrudh pension", "ghadpan pension", "pension nathi aavyu", "pension band"]),
            ("pen_widow", "વિધવા સહાય મળતી નથી", "Widow pension not received", P2,
             "District", "social_justice", 21,
             ["વિધવા સહાય", "વિધવા પેન્શન નથી મળતું", "ગંગા સ્વરૂપા સહાય"],
             ["vidhva sahay", "vidhva pension", "widow pension"]),
            ("pen_divyang", "દિવ્યાંગ સહાય", "Disability assistance", P2,
             "District", "social_justice", 21,
             ["દિવ્યાંગ સહાય", "અપંગ પેન્શન", "દિવ્યાંગ પ્રમાણપત્ર"],
             ["divyang sahay", "apang pension", "disability pension"]),
            # Every keyword names the pension. "અરજી કરવી છે" ("I want to apply") used to be
            # here and sent any application at all to the pension branch.
            ("pen_new_application", "નવી પેન્શન અરજી", "New pension application", P3,
             "District", "social_justice", 30,
             ["નવી પેન્શન અરજી", "પેન્શન ફોર્મ", "પેન્શન માટે અરજી", "પેન્શનની અરજી"],
             ["navi pension arji", "pension form", "pension mate arji"]),
        ],
    },
    {
        "code": "scheme", "name_gu": "યોજનાનો લાભ", "name_en": "Scheme benefit",
        "icon": "gift", "default_priority": P3,
        "subs": [
            ("sch_housing", "આવાસ યોજનાનો લાભ બાકી", "Housing scheme benefit pending", P3,
             "Taluka", "rural_dev", 30,
             ["આવાસ યોજના", "ઘરનો હપ્તો નથી આવ્યો", "આવાસનો લાભ બાકી", "પ્રધાનમંત્રી આવાસ"],
             ["awas yojana", "ghar no hapto", "awas no labh", "pm awas"]),
            ("sch_toilet", "શૌચાલય સહાય બાકી", "Toilet assistance pending", P3,
             "Taluka", "rural_dev", 30,
             ["શૌચાલય સહાય", "સંડાસની ગ્રાન્ટ", "શૌચાલયના પૈસા"],
             ["shauchalay sahay", "sandas grant", "toilet na paisa"]),
            ("sch_ration_card", "રેશન કાર્ડની બાબત", "Ration card issue", P3,
             "Taluka", "revenue", 15,
             ["રેશન કાર્ડ", "બારકોડ રેશનકાર્ડ", "નામ ઉમેરવું", "રાશન નથી મળતું"],
             ["ration card", "ration nathi maltu", "nam umervu"]),
            ("sch_mgnrega", "મનરેગા કામ / મજૂરી", "MGNREGA work or wages", P2,
             "Taluka", "rural_dev", 15,
             ["મનરેગા", "રોજગાર બાંહેધરી", "મજૂરી નથી મળી", "કામ નથી મળતું"],
             ["manrega", "mgnrega", "majuri nathi mali", "kam nathi maltu"]),
            ("sch_agri", "ખેતી સહાય", "Agriculture assistance", P3,
             "Taluka", "rural_dev", 30,
             ["ખેતી સહાય", "પાક વીમો", "બિયારણ સહાય", "પાક નુકસાન"],
             ["kheti sahay", "pak vimo", "biyaran sahay", "pak nuksan"]),
        ],
    },
    {
        "code": "health", "name_gu": "આરોગ્ય", "name_en": "Health",
        "icon": "stethoscope", "default_priority": P2,
        "subs": [
            ("hea_staff_absent", "આરોગ્ય કેન્દ્રમાં સ્ટાફ ગેરહાજર", "PHC staff absent", P2,
             "Taluka", "health", 7,
             ["દવાખાનામાં ડોક્ટર નથી", "સ્ટાફ ગેરહાજર", "નર્સ આવતી નથી", "આરોગ્ય કેન્દ્ર બંધ"],
             ["davakhana ma doctor nathi", "staff gerhajar", "nurse aavti nathi"]),
            ("hea_medicine", "દવા ઉપલબ્ધ નથી", "Medicines not available", P2,
             "Taluka", "health", 7,
             ["દવા નથી મળતી", "દવાનો જથ્થો નથી", "દવાખાનામાં દવા નથી"],
             ["dava nathi malti", "medicine nathi", "dava nathi"]),
            ("hea_ambulance", "એમ્બ્યુલન્સ સેવા", "Ambulance service", P1,
             "Taluka", "health", 2,
             ["એમ્બ્યુલન્સ આવતી નથી", "108 આવી નથી", "એમ્બ્યુલન્સ સેવા"],
             ["ambulance aavti nathi", "108 aavi nathi", "ambulance seva"]),
            ("hea_epidemic", "રોગચાળો / મચ્છરનો ઉપદ્રવ", "Disease outbreak or mosquito breeding", P1,
             "Taluka", "health", 2,
             ["રોગચાળો", "ડેન્ગ્યુ", "મેલેરિયા", "મચ્છરનો ઉપદ્રવ", "ઝાડા ઉલટી"],
             ["rogchalo", "dengue", "malaria", "machhar no upadrav", "jada ulti"]),
        ],
    },
    {
        "code": "education", "name_gu": "શિક્ષણ", "name_en": "Education",
        "icon": "school", "default_priority": P3,
        "subs": [
            ("edu_teacher_absent", "શિક્ષક ગેરહાજર", "Teacher absent", P2,
             "Taluka", "education", 7,
             ["શિક્ષક આવતા નથી", "શિક્ષક ગેરહાજર", "શાળામાં શિક્ષક નથી"],
             ["shikshak aavta nathi", "teacher gerhajar", "shala ma shikshak nathi"]),
            ("edu_midday_meal", "મધ્યાહન ભોજનની ફરિયાદ", "Mid-day meal problem", P2,
             "Taluka", "education", 7,
             ["મધ્યાહન ભોજન", "જમવાનું બરાબર નથી", "ભોજનની ગુણવત્તા"],
             ["madhyahn bhojan", "mid day meal", "jamvanu barabar nathi"]),
            ("edu_school_building", "શાળાનું મકાન જર્જરિત", "School building needs repair", P3,
             "Taluka", "education", 30,
             ["શાળાનું મકાન", "ઓરડો જર્જરિત", "છત પડે છે", "શાળા રિપેર"],
             ["shala nu makan", "ordo jarjarit", "chhat pade chhe"]),
            ("edu_admission", "પ્રવેશ / દાખલો", "Admission or school certificate", P3,
             "Taluka", "education", 15,
             ["પ્રવેશ નથી મળતો", "દાખલો જોઈએ", "એલસી જોઈએ"],
             ["pravesh nathi malto", "dakhlo joie", "lc joie"]),
        ],
    },
    {
        "code": "other", "name_gu": "અન્ય", "name_en": "Other",
        "icon": "dots", "default_priority": P3,
        "subs": [
            ("oth_revenue_land", "જમીન / મહેસૂલ બાબત", "Land or revenue matter", P3,
             "Taluka", "revenue", 30,
             ["જમીનનો પ્રશ્ન", "સાત બાર", "7/12 ઉતારો", "હદ નિશાન", "મહેસૂલ"],
             ["jamin no prashn", "sat bar", "7/12 utaro", "had nishan"]),
            ("oth_stray_cattle", "રખડતાં ઢોર", "Stray cattle", P3,
             "GramPanchayat", "animal_husbandry", 7,
             ["રખડતા ઢોર", "ઢોર રસ્તા પર", "ગાય બળદ રખડે"],
             ["rakhadta dhor", "dhor rasta par", "gay balad rakhde"]),
            ("oth_general", "અન્ય ફરિયાદ", "Other complaint", P3,
             "Taluka", "panchayat", 15,
             ["ફરિયાદ", "અરજી", "રજૂઆત"],
             ["fariyad", "arji", "rajuaat"]),
        ],
    },
]

# Safety words that force P1 regardless of what the model says (CLAUDE.md section 6).
SAFETY_OVERRIDES = [
    {"code": "fallen_live_wire", "priority": P1, "force_sub_category": "elec_wire_fallen",
     "reason_gu": "વીજ વાયર પડેલો - જીવનું જોખમ", "reason_en": "Fallen live wire - danger to life",
     "gu": ["વાયર તૂટીને પડ્યો", "વીજ વાયર પડ્યો", "કરંટ લાગ્યો", "કરંટ લાગે"],
     "roman": ["wire tutine padyo", "current lagyo", "live wire", "wire padyo"]},
    {"code": "contaminated_drinking_water", "priority": P1, "force_sub_category": "water_contaminated",
     "reason_gu": "દૂષિત પીવાનું પાણી - આરોગ્યનું જોખમ", "reason_en": "Contaminated drinking water - health risk",
     "gu": ["ગંદુ પાણી પીવે", "દૂષિત પાણી", "પાણીથી બીમાર", "પાણી પીને બીમાર"],
     "roman": ["dushit pani", "gandu pani pive", "pani thi bimar"]},
    {"code": "sewage_near_school", "priority": P1, "force_sub_category": "san_sewage_near_school",
     "reason_gu": "શાળા પાસે ગટરનું પાણી - બાળકોનું આરોગ્ય", "reason_en": "Sewage near school - health of children",
     "gu": ["શાળા પાસે ગટર", "સ્કૂલ પાસે ગંદું પાણી", "આંગણવાડી પાસે ગટર",
            "શાળાની બાજુમાં ગટર", "શાળા નજીક ગટર", "સ્કૂલની બાજુમાં ગટર"],
     "roman": ["shala pase gutter", "school pase gandu pani", "anganwadi pase gutter", "shala ni bajuma gutter"]},
    {"code": "no_water_3_days", "priority": P1, "force_sub_category": "water_no_supply",
     "reason_gu": "ત્રણ કે વધુ દિવસથી પાણી નથી", "reason_en": "No drinking water for 3+ days",
     # Phrases must carry a number of 3 or more. Any other count is caught by the numeric
     # rule in ai/app/safety.py. A bare "દિવસથી પાણી નથી આવતું" used to be here and fired
     # for "two days" too.
     "gu": ["ત્રણ દિવસથી પાણી નથી", "ચાર દિવસથી પાણી નથી", "અઠવાડિયાથી પાણી નથી"],
     "roman": ["tran divas thi pani nathi", "char divas thi pani nathi", "athvadiya thi pani nathi"]},
    {"code": "disease_outbreak", "priority": P1, "force_sub_category": "hea_epidemic",
     "reason_gu": "રોગચાળો ફેલાયો", "reason_en": "Disease outbreak",
     "gu": ["રોગચાળો", "ઝાડા ઉલટી", "ડેન્ગ્યુ ફેલાયો", "કોલેરા"],
     "roman": ["rogchalo", "jada ulti", "dengue felayo", "cholera"]},
]

# ---------------------------------------------------------------------------
# 2. Branches. is_external = handled outside the Panchayat system.
# ---------------------------------------------------------------------------
BRANCHES = [
    ("panchayat",        "પંચાયત શાખા",                 "Panchayat",                      "GramPanchayat|Taluka|District", 0),
    ("water_supply",     "પાણી પુરવઠા શાખા",             "Water Supply",                   "GramPanchayat|Taluka|District", 0),
    ("sanitation",       "સફાઈ શાખા",                   "Sanitation",                     "GramPanchayat|Taluka",          0),
    ("construction",     "બાંધકામ શાખા (પંચાયત)",         "Construction (R&B Panchayat)",   "Taluka|District",               0),
    ("social_justice",   "સમાજ કલ્યાણ શાખા",             "Social Justice",                 "District",                      0),
    ("rural_dev",        "ગ્રામ વિકાસ શાખા",             "Rural Development",              "Taluka|District",               0),
    ("health",           "આરોગ્ય શાખા",                  "Health",                         "Taluka|District",               0),
    ("education",        "શિક્ષણ શાખા",                  "Education",                      "Taluka|District",               0),
    ("revenue",          "મહેસૂલ શાખા",                  "Revenue",                        "Taluka|District",               0),
    ("animal_husbandry", "પશુપાલન શાખા",                 "Animal Husbandry",               "GramPanchayat|Taluka",          0),
    ("electricity_ext",  "વીજ કંપની (બહારની સંસ્થા)",     "Electricity company (external)", "External",                      1),
]

# ---------------------------------------------------------------------------
# 3. Jurisdictions. District and talukas are from problem statement PS000190.
#    Gram Panchayats and villages are PLACEHOLDERS.
# ---------------------------------------------------------------------------
TALUKAS = [
    ("T-BOTAD",   "બોટાદ",  "Botad",   22.169, 71.666),
    ("T-BARWALA", "બરવાળા", "Barwala", 22.165, 71.896),
    ("T-GADHADA", "ગઢડા",   "Gadhada", 21.966, 71.575),
    ("T-RANPUR",  "રાણપુર", "Ranpur",  22.362, 71.757),
]
GP_PER_TALUKA = 3
VILLAGES_PER_GP = 2

GU_DIGITS = {"1": "૧", "2": "૨", "3": "૩", "4": "૪", "5": "૫",
             "6": "૬", "7": "૭", "8": "૮", "9": "૯", "0": "૦"}


def gu_num(n):
    return "".join(GU_DIGITS[c] for c in str(n))


def write_csv(path, header, rows):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w", newline="", encoding="utf-8") as f:
        w = csv.writer(f, lineterminator="\n")
        w.writerow(header)
        w.writerows(rows)
    print("  wrote %-42s %d rows" % (os.path.relpath(path, HERE), len(rows)))


def write_json(path, obj):
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        json.dump(obj, f, ensure_ascii=False, indent=2)
        f.write("\n")
    print("  wrote %-42s" % os.path.relpath(path, HERE))


def build_taxonomy():
    cats = []
    for c in CATEGORIES:
        cats.append({
            "code": c["code"],
            "name_gu": c["name_gu"],
            "name_en": c["name_en"],
            "icon": c["icon"],
            "default_priority": c["default_priority"],
            "sub_categories": [
                {"code": s[0], "name_gu": s[1], "name_en": s[2], "default_priority": s[3]}
                for s in c["subs"]
            ],
        })
    return {
        "version": VERSION,
        "note": "Two-level taxonomy (CLAUDE.md section 4). Priorities here are defaults; the "
                "safety-word rules in keywords.json can force P1.",
        "priorities": {
            "P1": {"name_gu": "અતિ તાકીદ", "name_en": "Critical"},
            "P2": {"name_gu": "તાકીદ", "name_en": "High"},
            "P3": {"name_gu": "સામાન્ય", "name_en": "Normal"},
        },
        "categories": cats,
    }


def build_sla_rows():
    rows = []
    for c in CATEGORIES:
        for s in c["subs"]:
            rows.append([c["code"], s[0], s[2], s[4], s[5], s[6], s[3], "true",
                         "placeholder - confirm with DDO office"])
    return rows


def build_keywords():
    subs = {}
    for c in CATEGORIES:
        for s in c["subs"]:
            subs[s[0]] = {"category": c["code"], "gu": s[7], "roman": s[8]}
    return {
        "version": VERSION,
        "note": "Used by the AI service when LLM_PROVIDER=none (CLAUDE.md section 6). "
                "gu = Gujarati script, roman = Romanised Gujarati as people actually type it.",
        "match": {"min_score": 0.35, "roman_fuzzy_threshold": 82},
        "safety_overrides": SAFETY_OVERRIDES,
        "sub_categories": subs,
    }


def build_jurisdictions():
    rows = [["D-BTD", "District", "બોટાદ", "Botad", "", "", 22.169, 71.666, "false",
             "District from problem statement PS000190; lat/lng approximate, LGD code to confirm"]]
    rng = random.Random(20260101)
    for tcode, tgu, ten, tlat, tlng in TALUKAS:
        rows.append([tcode, "Taluka", tgu, ten, "D-BTD", "", tlat, tlng, "false",
                     "Taluka from problem statement PS000190; lat/lng approximate, LGD code to confirm"])
        for g in range(1, GP_PER_TALUKA + 1):
            gcode = "GP-%s-%02d" % (ten.upper()[:3], g)
            ggu = "નમૂના ગ્રામ પંચાયત %s-%s" % (tgu, gu_num(g))
            gen = "Sample Gram Panchayat %s-%d" % (ten, g)
            glat = round(tlat + rng.uniform(-0.05, 0.05), 5)
            glng = round(tlng + rng.uniform(-0.05, 0.05), 5)
            rows.append([gcode, "GramPanchayat", ggu, gen, tcode, "", glat, glng, "true",
                         "PLACEHOLDER - replace with the LGD Gram Panchayat list"])
            for v in range(1, VILLAGES_PER_GP + 1):
                vcode = "%s-V%d" % (gcode, v)
                n = (g - 1) * VILLAGES_PER_GP + v
                vgu = "નમૂના ગામ %s-%s" % (tgu, gu_num(n))
                ven = "Sample Village %s-%d" % (ten, n)
                vlat = round(glat + rng.uniform(-0.02, 0.02), 5)
                vlng = round(glng + rng.uniform(-0.02, 0.02), 5)
                rows.append([vcode, "Village", vgu, ven, gcode, "", vlat, vlng, "true",
                             "PLACEHOLDER - replace with the LGD village directory"])
    return rows


def build_officers(jur_rows):
    """One sample officer per (branch, jurisdiction) the routing rules can reach, plus a
    Talati per GP, a TDO per taluka, the DDO, operators, an admin and the external contact."""
    by_level = {}
    for r in jur_rows:
        by_level.setdefault(r[1], []).append(r)

    rows = []
    seq = [0]

    def mobile():
        # Fake, obviously-not-real test numbers. Never dial these.
        seq[0] += 1
        return "99999%05d" % seq[0]

    def add(code, name_gu, name_en, role, branch, jur, desig_gu, desig_en):
        rows.append([code, name_gu, name_en, role, branch, jur, desig_gu, desig_en,
                     mobile(), "%s@example.com" % code.lower().replace("_", "."), "true"])

    branch_levels = {b[0]: b[3].split("|") for b in BRANCHES}
    branch_gu = {b[0]: b[1] for b in BRANCHES}
    branch_en = {b[0]: b[2] for b in BRANCHES}

    # District
    add("DDO_BTD", "નમૂના જિલ્લા વિકાસ અધિકારી", "Sample District Development Officer",
        "ddo", "", "D-BTD", "જિલ્લા વિકાસ અધિકારી", "District Development Officer")
    for b in BRANCHES:
        if "District" not in branch_levels[b[0]]:
            continue
        add("BO_D_%s" % b[0].upper(),
            "નમૂના શાખા અધિકારી (%s)" % branch_gu[b[0]],
            "Sample Branch Officer (%s, District)" % branch_en[b[0]],
            "branch_officer", b[0], "D-BTD",
            "જિલ્લા %s" % branch_gu[b[0]], "District %s Officer" % branch_en[b[0]])

    # Taluka
    for tcode, tgu, ten, _lat, _lng in TALUKAS:
        add("TDO_%s" % ten.upper()[:3],
            "નમૂના તાલુકા વિકાસ અધિકારી (%s)" % tgu,
            "Sample Taluka Development Officer (%s)" % ten, "tdo", "", tcode,
            "તાલુકા વિકાસ અધિકારી", "Taluka Development Officer")
        for b in BRANCHES:
            if "Taluka" not in branch_levels[b[0]]:
                continue
            add("BO_%s_%s" % (ten.upper()[:3], b[0].upper()),
                "નમૂના શાખા અધિકારી (%s, %s)" % (branch_gu[b[0]], tgu),
                "Sample Branch Officer (%s, %s)" % (branch_en[b[0]], ten),
                "branch_officer", b[0], tcode,
                "%s અધિકારી" % branch_gu[b[0]], "%s Officer" % branch_en[b[0]])
        add("OP_%s" % ten.upper()[:3], "નમૂના ઇનવર્ડ ક્લાર્ક (%s)" % tgu,
            "Sample Inward Clerk (%s)" % ten, "operator", "", tcode,
            "ઇનવર્ડ ક્લાર્ક", "Inward Clerk")

    # Gram Panchayat: the Talati is the single point of contact for every GP-level branch.
    for r in by_level.get("GramPanchayat", []):
        gcode, ggu, gen = r[0], r[2], r[3]
        add("TAL_%s" % gcode.replace("-", "_"),
            "નમૂના તલાટી કમ મંત્રી (%s)" % ggu, "Sample Talati cum Mantri (%s)" % gen,
            "talati", "panchayat", gcode, "તલાટી કમ મંત્રી", "Talati cum Mantri")

    # SWAGAT desk, admin, and the external contact that Forwarded tickets are tracked against.
    add("OP_SWAGAT", "નમૂના સ્વાગત ડેસ્ક ઓપરેટર", "Sample SWAGAT desk operator",
        "operator", "", "D-BTD", "સ્વાગત ડેસ્ક", "SWAGAT desk")
    add("ADMIN", "નમૂના સિસ્ટમ એડમિન", "Sample system administrator",
        "admin", "", "D-BTD", "સિસ્ટમ એડમિન", "System administrator")
    add("EXT_ELEC", "નમૂના વીજ કંપની સંપર્ક", "Sample electricity company contact",
        "external_contact", "electricity_ext", "D-BTD",
        "વીજ કંપની સંપર્ક", "Electricity company contact")
    return rows


def build_holidays():
    """Only fixed-date holidays are marked confirmed. Festival dates move every year and must
    be copied from the Gujarat government holiday list - see docs/open-questions.md."""
    return [
        ["2026-01-14", "ઉત્તરાયણ (મકર સંક્રાંતિ)", "Uttarayan (Makar Sankranti)", "state", "false",
         "Usually 14 January but confirm against the 2026 Gujarat holiday list"],
        ["2026-01-26", "પ્રજાસત્તાક દિન", "Republic Day", "national", "true", "Fixed date"],
        ["2026-05-01", "ગુજરાત સ્થાપના દિન", "Gujarat Day", "state", "true", "Fixed date"],
        ["2026-08-15", "સ્વતંત્રતા દિન", "Independence Day", "national", "true", "Fixed date"],
        ["2026-10-02", "ગાંધી જયંતી", "Gandhi Jayanti", "national", "true", "Fixed date"],
        ["2026-12-25", "નાતાલ", "Christmas", "national", "true", "Fixed date"],
    ]


def main():
    print("Generating SAMPLE data (nothing here is real Botad data):")
    write_json(os.path.join(HERE, "taxonomy.json"), build_taxonomy())
    write_csv(os.path.join(HERE, "sla.csv"),
              ["category_code", "sub_category_code", "sub_category_en", "level", "branch_code",
               "sla_days", "priority", "is_sample", "source_note"],
              build_sla_rows())
    write_json(os.path.join(HERE, "keywords.json"), build_keywords())
    write_csv(os.path.join(MASTERS, "branches.csv"),
              ["code", "name_gu", "name_en", "levels", "is_external"],
              [list(b) for b in BRANCHES])
    jur = build_jurisdictions()
    write_csv(os.path.join(MASTERS, "jurisdictions.csv"),
              ["code", "level", "name_gu", "name_en", "parent_code", "lgd_code", "lat", "lng",
               "is_sample", "notes"], jur)
    write_csv(os.path.join(MASTERS, "officers.csv"),
              ["code", "name_gu", "name_en", "role", "branch_code", "jurisdiction_code",
               "designation_gu", "designation_en", "mobile", "email", "is_sample"],
              build_officers(jur))
    write_csv(os.path.join(MASTERS, "holidays_2026.csv"),
              ["date", "name_gu", "name_en", "type", "is_confirmed", "notes"],
              build_holidays())
    print("Done.")


if __name__ == "__main__":
    main()
