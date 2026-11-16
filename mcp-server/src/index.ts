import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { StdioServerTransport } from "@modelcontextprotocol/sdk/server/stdio.js";
import { initializeApp, applicationDefault } from "firebase-admin/app";
import { getFirestore, FieldValue } from "firebase-admin/firestore";
import { z } from "zod";

initializeApp({ credential: applicationDefault() });
const db = getFirestore();
const USER_UID = process.env.LIQUIDC_USER_UID ?? "";

/**
 * Calcula la fecha lógica con corte a las 04:00 AM en la zona horaria configurada (America/Argentina/Buenos_Aires).
 */
function getLogicalDateParts(offsetDays = 0): { yearMonth: string; docId: string; dayKey: string } {
  const shifted = new Date(Date.now() - 4 * 3600 * 1000 + offsetDays * 86400 * 1000);
  const fmt = new Intl.DateTimeFormat("en-CA", {
    timeZone: process.env.TZ ?? "America/Argentina/Buenos_Aires",
    year: "numeric",
    month: "2-digit",
    day: "2-digit",
  });
  const [yyyy, mm, dd] = fmt.format(shifted).split("-");
  return {
    yearMonth: `${yyyy}-${mm}`,
    docId: `logs_${yyyy}_${mm}`,
    dayKey: dd,
  };
}

const server = new McpServer({
  name: "LiquidC-Activity-MCP",
  version: "1.0.0",
});

// 1. Listar categorías y actividades activas
server.tool(
  "list_activities",
  "Lista todas las categorías y actividades activas en LiquidC junto con su estado en el día lógico actual (corte 04:00 AM).",
  {},
  async () => {
    const userRoot = db.collection("users").doc(USER_UID);
    const { docId, dayKey } = getLogicalDateParts(0);
    const [actsSnap, logSnap] = await Promise.all([
      userRoot.collection("activities").where("isArchived", "==", false).get(),
      userRoot.collection("activity_logs").doc(docId).get(),
    ]);

    const completedToday = new Set<string>((logSnap.data()?.days?.[dayKey] as string[]) ?? []);
    const items = actsSnap.docs.map((d) => ({
      id: d.id,
      name: d.data().name,
      categoryId: d.data().categoryId,
      completedToday: completedToday.has(d.id),
      hasMarkdown: Boolean(d.data().markdownContent),
    }));

    return {
      content: [{ type: "text", text: JSON.stringify(items, null, 2) }],
    };
  }
);

// 2. Marcar o desmarcar actividad en Hoy o Ayer (atómico con ArrayUnion / ArrayRemove)
server.tool(
  "toggle_activity",
  "Marca o desmarca una actividad en Hoy (offsetDays=0) o Ayer (offsetDays=-1) de forma atómica.",
  {
    activityId: z.string(),
    completed: z.boolean(),
    offsetDays: z.number().int().min(-1).max(0).default(0),
  },
  async ({ activityId, completed, offsetDays }) => {
    const { yearMonth, docId, dayKey } = getLogicalDateParts(offsetDays);
    const logRef = db.collection("users").doc(USER_UID).collection("activity_logs").doc(docId);

    await logRef.set(
      {
        yearMonth,
        days: {
          [dayKey]: completed
            ? FieldValue.arrayUnion(activityId)
            : FieldValue.arrayRemove(activityId),
        },
        updatedAt: new Date().toISOString(),
      },
      { merge: true }
    );

    return {
      content: [
        {
          type: "text",
          text: `Actividad ${activityId} ${completed ? "marcada" : "desmarcada"} en ${yearMonth}-${dayKey}.`,
        },
      ],
    };
  }
);

// 3. Actualizar rutina o apuntes en Markdown desde Gemini
server.tool(
  "update_activity_markdown",
  "Actualiza el contenido Markdown de una actividad (ej. ajustar la rutina de movilidad o ejercicio en casa).",
  {
    activityId: z.string(),
    markdownContent: z.string(),
  },
  async ({ activityId, markdownContent }) => {
    const actRef = db.collection("users").doc(USER_UID).collection("activities").doc(activityId);
    await actRef.set(
      {
        markdownContent,
        hasDetail: markdownContent.trim().length > 0,
      },
      { merge: true }
    );

    return {
      content: [{ type: "text", text: `Markdown actualizado para ${activityId}.` }],
    };
  }
);

// 4. Archivar o reactivar actividad (Soft Delete preservando la grilla histórica #ccff11)
server.tool(
  "set_activity_archived",
  "Archiva (Soft Delete) o reactiva una actividad sin alterar sus registros históricos en la grilla.",
  {
    activityId: z.string(),
    isArchived: z.boolean(),
  },
  async ({ activityId, isArchived }) => {
    const actRef = db.collection("users").doc(USER_UID).collection("activities").doc(activityId);
    await actRef.set(
      {
        isArchived,
        archivedAt: isArchived ? new Date().toISOString() : null,
      },
      { merge: true }
    );

    return {
      content: [
        {
          type: "text",
          text: `Actividad ${activityId} ${isArchived ? "archivada" : "reactivada"}.`,
        },
      ],
    };
  }
);

const transport = new StdioServerTransport();
await server.connect(transport);
