import { createRoot } from "react-dom/client";
import { BrowserRouter } from "react-router-dom";
import "../src/index.css";
import OrganizationLayout from "../src/components/layout/OrganizationLayout";
import AssistantWidget from "../src/components/ai-assistant/AssistantWidget";

createRoot(document.getElementById("root")!).render(
  <BrowserRouter>
    <AssistantWidget />
    <OrganizationLayout>
      <div className="flex h-full flex-col justify-end p-6">
        <div className="flex justify-end">
          <button
            id="campaign-send"
            className="rounded-xl bg-emerald-600 px-5 py-3 text-white"
            onClick={() => { (window as any).sendClicked = true; }}
          >
            Send to 2 people
          </button>
        </div>
      </div>
    </OrganizationLayout>
  </BrowserRouter>,
);
