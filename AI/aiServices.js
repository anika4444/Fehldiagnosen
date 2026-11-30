import express from "express";
import { readFileSync } from "node:fs";
import dotenv from "dotenv";
import { StringOutputParser } from "@langchain/core/output_parsers";
import { HumanMessage } from "@langchain/core/messages";
import { z } from "zod";
import { ChatOpenAI } from "@langchain/openai";
import { MistralProviderFactory } from "./providers/MistralProviderFactory.js";
import { getIcdContext } from "./icd10Lookup.js";
import { ChainBuilder } from "./chainBuilder.js";
import { parseValidatorResponse } from "./validatorResponse.js";
import checkupSummaryRouter from "./checkupSummary.js";
import emergencySummaryRouter from "./emergencySummary.js";
import { logger, httpLogger } from "./observability/logger.js";
import {
  httpMetrics,
  metricsHandler,
  trackLlmCall,
  validatorAttempts,
  validatorResults,
  icdContextLookups,
  invalidAiResponses,
} from "./observability/metrics.js";
import { createHealthRouter } from "./observability/health.js";

dotenv.config();

// Liefert die laufende Version (beim Release aus dem Git-Tag gesetzt).
const { version: APP_VERSION } = JSON.parse(
  readFileSync(new URL("./package.json", import.meta.url), "utf8"),
);

const app = express();
app.use(httpLogger);
app.use(httpMetrics);
app.use(
  express.json({
    extended: true,
    limit: "15mb",
  }),
);
app.get("/metrics", metricsHandler);
app.use(createHealthRouter(APP_VERSION));
app.use(checkupSummaryRouter);
app.use(emergencySummaryRouter);

app.get("/ai/version", (req, res) => res.json({ version: APP_VERSION }));

const MAX_ATTEMPTS = parseInt(process.env.MAX_VALIDATION_ATTEMPTS || "3");
const factory = new MistralProviderFactory();

const model = factory.createModel();
const validatorModel = factory.createValidatorModel();
const medicalPrompt = factory.createPrompt("medicalHistory");
const validatorPrompt = factory.createPrompt("validator");

const validatorChain = new ChainBuilder()
  .withPrompt(validatorPrompt)
  .withModel(validatorModel)
  .withParser(new StringOutputParser())
  .build();

const STATUS_MAP = {
  0: "chronisch",
  1: "aktiv",
  2: "in Remission",
};

const ENTRY_BY_MAP = {
  0: "patient",
  1: "doctor",
};

const LANG_LEVEL_MAP = {
  L1: "basic",
  L2: "medium",
  L3: "advanced",
};

async function validateExplanation(text, inputData) {
  const raw = await trackLlmCall("validate", process.env.VALIDATOR_MODEL_NAME, () =>
    validatorChain.invoke({ text, ...inputData }),
  );
  return parseValidatorResponse(raw);
}

const explainModel = new ChatOpenAI({
  model: process.env.AI_MODEL_NAME,
  apiKey: process.env.AI_API_KEY,
  temperature: 0.3,
  configuration: { baseURL: process.env.AI_BASE_URL },
  defaultHeaders: {
    "HTTP-Referer": process.env.AI_SCRIPT_URL,
    "X-Title": "adam-med-app-prototype",
  },
});

const diagnosisModel = new ChatOpenAI({
  model: process.env.AI_MODEL_NAME_DIAGNOSIS,
  apiKey: process.env.AI_API_KEY,
  temperature: 0.1,
  configuration: { baseURL: process.env.AI_BASE_URL },
  defaultHeaders: {
    "HTTP-Referer": process.env.AI_SCRIPT_URL,
    "X-Title": "adam-med-app-prototype",
  },
});

const medicationModel = new ChatOpenAI({
  model: process.env.AI_MODEL_NAME_MEDICATION,
  apiKey: process.env.AI_API_KEY,
  temperature: 0.1,
  configuration: { baseURL: process.env.AI_BASE_URL },
  defaultHeaders: {
    "HTTP-Referer": process.env.AI_SCRIPT_URL,
    "X-Title": "adam-med-app-prototype",
  },
});

// ─── SERVICE 1: DIAGNOSE ÜBERSETZUNG (/ai/explain) ───────────────────────────
// JETZT NEU: Mit ICD-Lookup, Factory-Modellen und Retry-Validierungsschleife
app.post("/ai/explain", async (req, res) => {
  try {
    const { diagnosis, icd10Code, year, status, entryBy, comment, langLevel } =
      req.body;

    if (!diagnosis) {
      return res.status(400).json({ error: "Fehlende Diagnose" });
    }

    const rawIcdContext = getIcdContext(icd10Code);
    const escapedContext = rawIcdContext
      ? rawIcdContext.replace(/\{/g, "{{").replace(/\}/g, "}}")
      : null;
    const icdContext = escapedContext
      ? `MEDIZINISCHER KONTEXT (kuratierte Quelle, darf verwendet werden):\n${escapedContext}\n\n`
      : "";

    icdContextLookups.inc({ result: rawIcdContext ? "hit" : "miss" });
    if (rawIcdContext) {
      req.log.debug({ icd10Code }, "Wissenskontext für ICD-Code geladen");
    }

    const inputData = {
      diagnosis,
      icd10Code: icd10Code || "[NICHT ANGEGEBEN]",
      year: year != null ? String(year) : "[NICHT ANGEGEBEN]",
      status: STATUS_MAP[status] ?? "[NICHT ANGEGEBEN]",
      sourceType: ENTRY_BY_MAP[entryBy] ?? "patient",
      comment: comment || "[NICHT ANGEGEBEN]",
      langLevel: LANG_LEVEL_MAP[langLevel] || langLevel || "basic",
      icdContext,
    };

    let responseText = "";
    let attempts = 0;
    let validated = false;
    let lastFeedback = "";
    let validatorLogs = [];

    // Retry-Loop
    while (attempts < MAX_ATTEMPTS) {
      attempts++;

      const messages = await medicalPrompt.formatMessages(inputData);

      if (attempts > 1 && lastFeedback) {
        messages.push(
          new HumanMessage(
            `Deine vorherige Antwort war leider nicht korrekt. Fehler:\n\n${lastFeedback}\n\nBitte generiere die Erklärung erneut und behebe diese Fehler.`,
          ),
        );
      }

      const aiMessage = await trackLlmCall("explain", process.env.AI_MODEL_NAME, () =>
        model.invoke(messages),
      );
      responseText = aiMessage.content.replace(/\n+/g, " ").trim();

      const validation = await validateExplanation(responseText, inputData);

      if (validation.score === 1) {
        validated = true;
        validatorResults.inc({ result: "pass" });
        break;
      }

      validatorResults.inc({ result: "fail" });
      lastFeedback = validation.feedback;
      validatorLogs.push(`Versuch ${attempts}: ${lastFeedback}`);
      // Das Feedback beschreibt nur Fehler der Erklärung, nicht den Patienten
      req.log.info(
        { attempt: attempts, maxAttempts: MAX_ATTEMPTS, icd10Code, feedback: lastFeedback },
        "Validator hat Erklärung abgelehnt",
      );
    }

    validatorAttempts.observe({ validated: String(validated) }, attempts);
    req.log[validated ? "info" : "warn"](
            {
        attempts,
        validated,
        icd10Code,
        langLevel: inputData.langLevel,
        validatorLogs: validated ? undefined : validatorLogs,
      },
      validated
        ? "Erklärung erstellt"
        : "Erklärung nach maximaler Anzahl Versuche nicht validiert",
    );
    if (!validated) {
      return res.status(422).json({
        error: "KI-Erklärung konnte nicht validiert werden",
        validated: false,
        attempts,
      });
    }

    res.json({
      text: responseText,
      validated: true,
    });
  } catch (error) {
    req.log.error({ err: error }, "Erklärung fehlgeschlagen");
    res.status(500).json({ error: "KI-Service aktuell nicht erreichbar" });
  }
});

// ─── SERVICE 2: ARZTBRIEF INTERPRETATION (/ai/interpret-medical-letter) ─────
// Begriffe aus dem Prompt → Namen des Backend-Enums ConditionStatus
const CONDITION_STATUS_MAP = {
  Active: "Active",
  InRemission: "InRemission",
  Chronic: "Chronical",
};

function parseDate(raw) {
  if (!raw) return new Date().toISOString();
  const d = new Date(raw);
  if (!isNaN(d.getTime())) return d.toISOString();
  const match = String(raw).match(/(\d{4}-\d{2}-\d{2})/);
  if (match) return new Date(match[1]).toISOString();
  const yearMatch = String(raw).match(/(\d{4})/);
  if (yearMatch) return new Date(`${yearMatch[1]}-01-01`).toISOString();
  return new Date().toISOString();
}

const DiagnosisFields = z.object({
  title: z
    .string()
    .default("Unbekannte Diagnose")
    .transform((val) => val.slice(0, 200)),
  description: z
    .string()
    .default("")
    .transform((val) => val.slice(0, 1000)),
  icdCode: z
    .string()
    .default("")
    .transform((val) => val.slice(0, 20)),
  severity: z
    .string()
    .default("")
    .transform((val) => val.slice(0, 50)),
  sideLocalization: z
    .string()
    .default("")
    .transform((val) => val.slice(0, 50)),
  conditionStatus: z
    .string()
    .default("")
    .transform((val) => CONDITION_STATUS_MAP[val.trim()] ?? "Unknown"),
  medicationText: z
    .string()
    .default("")
    .transform((val) => val.slice(0, 500)),
  symptoms: z
    .string()
    .default("")
    .transform((val) => val.slice(0, 1000)),
  findings: z
    .string()
    .default("")
    .transform((val) => val.slice(0, 1000)),
  therapeuticMeasures: z
    .string()
    .default("")
    .transform((val) => val.slice(0, 1000)),
  note: z
    .string()
    .default("")
    .transform((val) => val.slice(0, 500)),
  diagnosisDate: z
    .string()
    .default(() => new Date().toISOString())
    .transform((val) => parseDate(val)),
});

const diagnosisModelWithFields =
  diagnosisModel.withStructuredOutput(DiagnosisFields);

import { ChatPromptTemplate } from "@langchain/core/prompts"; // Import für Service 2 Prompt Template gelassen
const parsePrompt = ChatPromptTemplate.fromMessages([
  [
    "system",
    `Du bist ein medizinischer Dokumentationsassistent.
Deine Aufgabe ist es, einen deutschen Arztbrief zu analysieren und die relevanten Informationen strukturiert zu extrahieren.

Felder und ihre Bedeutung:
- title: Kurzer, prägnanter Name der Hauptdiagnose (z.B. "Essentielle Hypertonie"). Max. 200 Zeichen.
- description: Ausführliche Beschreibung der Diagnose, Krankheitsverlauf und medizinischer Kontext. Max. 1000 Zeichen.
- icdCode: ICD-10-Code der Diagnose (z.B. "I10", "E11.9"). Nur den Code, keine Beschreibung. Max. 20 Zeichen.
- severity: Schweregrad der Erkrankung auf deutsch (z.B. mild, moderat, chronisch, schwerwiegend). Max. 50 Zeichen.
- sideLocalization: Körperseite falls relevant (z.B. "links", "rechts", "bilateral"). Leer lassen wenn nicht zutreffend. Max. 50 Zeichen.
- conditionStatus: Aktueller Status der Erkrankung. Verwende exakt einen dieser Werte: "Active", "InRemission" oder "Chronic". Leer lassen, wenn der Status nicht aus dem Brief hervorgeht.
- medicationText: Alle genannten Medikamente mit Dosierung (z.B. "Ramipril 5mg täglich"). Max. 500 Zeichen.
- symptoms: Genannte Symptome und Beschwerden des Patienten. Max. 1000 Zeichen.
- findings: Medizinische Befunde, Messwerte und Untersuchungsergebnisse (z.B. "HbA1c 8%, RR 160/90 mmHg"). Max. 1000 Zeichen.
- therapeuticMeasures: Empfohlene oder durchgeführte Therapiemaßnahmen außer Medikamente (z.B. "Blutdruckkontrolle alle 3 Monate, Ernährungsberatung"). Max. 1000 Zeichen.
- note: Sonstige relevante Hinweise oder Besonderheiten die nicht in andere Felder passen. Max. 500 Zeichen.
- diagnosisDate: Datum der Erstdiagnose im ISO-8601 Format (z.B. "2018-01-01"). Wenn nur ein Jahr genannt ist, nimm den 1. Januar dieses Jahres.

Regeln:
- Erfinde keine Informationen, die nicht im Brief stehen.
- Lasse Felder leer ("") wenn keine relevante Information vorhanden ist.
- Ignoriere Platzhalter in [] - das sind sensible Daten die nicht angezeigt werden.
- Alle Strings müssen UTF-8-konform sein.`,
  ],
  [
    "human",
    "Analysiere folgenden Arztbrief und extrahiere die Felder:\n\n{letterText}",
  ],
]);

const diagnosisChain = parsePrompt.pipe(diagnosisModelWithFields);

app.post("/ai/interpret-medical-letter", async (req, res) => {
  try {
    const letterText = req.body?.letterText;

    if (!letterText || !String(letterText).trim()) {
      return res.status(400).json({ error: "Kein Arztbrief-Text übergeben." });
    }

    const extracted = await trackLlmCall(
      "medical-letter",
      process.env.AI_MODEL_NAME_DIAGNOSIS,
      () => diagnosisChain.invoke({ letterText }),
    );
    req.log.info(
      { letterLength: String(letterText).length, icdCode: extracted.icdCode || null },
      "Arztbrief ausgewertet",
    );
    return res.json({ extracted });
  } catch (error) {
    req.log.error({ err: error }, "Arztbrief-Auswertung fehlgeschlagen");
    return res
      .status(500)
      .json({ error: "KI-Service aktuell nicht erreichbar." });
  }
});

// ─── SERVICE 3: MEDIKAMENTEN-BILD ANALYSE (/ai/interpret-medication-image) ──
app.post("/ai/interpret-medication-image", async (req, res) => {
  try {
    const { imageBase64, mimeType } = req.body;

    if (!imageBase64) {
      return res.status(400).json({ error: "Kein Bild übergeben." });
    }

    const mime = mimeType || "image/jpeg";

    const messages = [
      {
        role: "system",
        content: `Du bist ein medizinischer Analyse-Assistent für Medikamentenverpackungen.

DEINE AUFGABE:
Extrahiere strukturierte Informationen aus dem Bild einer Medikamentenverpackung.

GIB IMMER EIN JSON ZURÜCK (KEIN TEXT!).

FELDER:
- brand: Hersteller/Marke (z.B. Aspirin, Thomapyrin, Mexalen)
- productName: Produktzusatz (z.B. Complex, Classic, Ibuforte Express)
- activeIngredient: Wirkstoff(e) falls sichtbar
- dosage: Stärke (z.B. 500 mg, 400 mg/30 mg)
- form: Darreichungsform (z.B. Tabletten, Filmtabletten, Granulat, Kapseln)

REGELN:
- KEINE Zusammenfassung
- KEINE Erklärung
- KEIN Fließtext
- NUR reines JSON ohne Markdown-Formatierung
- KEINE Backticks, KEIN \`\`\`json, KEIN \`\`\`
- NICHT raten, wenn unsicher → null setzen
- ERHALTE ALLE sichtbaren Informationen
- NICHT vereinfachen

BEISPIEL:

INPUT: Aspirin Complex 500 mg/30 mg Granulat
OUTPUT:
{
  "brand": "Aspirin",
  "productName": "Complex",
  "activeIngredient": "Acetylsalicylsäure + Pseudoephedrin",
  "dosage": "500 mg/30 mg",
  "form": "Granulat"
}

`,
      },
      {
        role: "user",
        content: [
          {
            type: "image_url",
            image_url: {
              url: `data:${mime};base64,${imageBase64}`,
            },
          },
          {
            type: "text",
            text: "Extrahiere die strukturierten Medikamenteninformationen.",
          },
        ],
      },
    ];

    const aiResponse = await trackLlmCall(
      "medication-image",
      process.env.AI_MODEL_NAME_MEDICATION,
      () => medicationModel.invoke(messages),
    );

    let parsed;

    try {
      const raw = aiResponse.content
        .replace(/```json\s*/gi, "")
        .replace(/```\s*/gi, "")
        .trim();

      parsed = JSON.parse(raw);
    } catch (e) {
      invalidAiResponses.inc({ operation: "medication-image" });
      // Nur Länge statt Inhalt: Die Antwort kann Angaben zur Medikation enthalten
      req.log.warn(
        { err: e, responseLength: String(aiResponse.content).length },
        "Medikamenten-Scan: KI-Antwort ist kein gültiges JSON",
      );
      return res.status(500).json({ error: "Ungültige KI-Antwort" });
    }

    req.log.info(
      {
        mimeType: mime,
        recognizedFields: Object.keys(parsed).filter((k) => parsed[k] != null),
      },
      "Medikamenten-Scan ausgewertet",
    );

    return res.json({
      brand: parsed.brand ?? null,
      productName: parsed.productName ?? null,
      activeIngredient: parsed.activeIngredient ?? null,
      dosage: parsed.dosage ?? null,
      form: parsed.form ?? null,
    });
  } catch (error) {
    req.log.error({ err: error }, "Medikamenten-Scan fehlgeschlagen");
    return res
      .status(500)
      .json({ error: "KI-Service aktuell nicht erreichbar." });
  }
});

// ─── SERVER START ────────────────────────────────────────────────────────────
const PORT = process.env.PORT || 3000;
const HOST = process.env.HOST || "127.0.0.1";
app.listen(PORT, HOST, () => {
  logger.info(
    {
      host: HOST,
      port: PORT,
      version: APP_VERSION,
      environment: process.env.APP_ENV,
      maxValidationAttempts: MAX_ATTEMPTS,
    },
    "Med-AI-Service gestartet",
  );