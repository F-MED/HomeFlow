import { Component, inject, signal } from "@angular/core";
import { FormsModule } from "@angular/forms";
import { Icon } from "./shared";
import { request, Store } from "./store";
import type { Draft } from "./types";

interface Speech {
  lang: string;
  onresult: (event: { results: { transcript: string }[][] }) => void;
  onend: () => void;
  onerror: () => void;
  start(): void;
  abort(): void;
}
interface Browser {
  webkitSpeechRecognition?: new () => Speech;
  SpeechRecognition?: new () => Speech;
}

@Component({ selector: "hf-voice", imports: [FormsModule, Icon], templateUrl: "voice.html" })
export class Voice {
  s = inject(Store);
  t = this.s.t;
  text = signal("");
  recording = signal(false);
  wake = signal(false);
  busy = signal(false);
  draft = signal<Draft | null>(null);
  speech?: Speech;
  mic?: MediaRecorder;
  close() {
    if (this.mic && this.recording()) {
      this.mic.onstop = null;
      this.stop();
    }
    this.s.close();
    this.text.set("");
    this.draft.set(null);
    if (!this.wake()) this.speech?.abort();
  }
  stop() {
    this.mic?.stream.getTracks().forEach((t) => {
      t.stop();
    });
    if (this.mic?.state === "recording") this.mic.stop();
    this.recording.set(false);
  }
  async listen() {
    if (!this.s.status().speech) {
      this.browser(false);
      return;
    }
    try {
      this.mic = new MediaRecorder(await navigator.mediaDevices.getUserMedia({ audio: true }));
      const parts: Blob[] = [];
      this.mic.ondataavailable = (e) => parts.push(e.data);
      this.mic.onstop = async () => {
        this.busy.set(true);
        try {
          this.text.set(
            (await request<{ text: string }>("voice", new Blob(parts, { type: parts[0].type }))).text,
          );
        } catch (e) {
          this.s.report(e);
        } finally {
          this.busy.set(false);
        }
      };
      this.mic.start();
      this.recording.set(true);
    } catch {
      this.s.report("microphone");
    }
  }
  browser(handsFree: boolean) {
    this.mute();
    const w = window as Browser;
    const SpeechApi = w.SpeechRecognition ?? w.webkitSpeechRecognition;
    if (!SpeechApi) {
      this.s.report("microphone");
      return;
    }
    if (!confirm(this.t("O navegador pode enviar áudio ao provedor de voz. Continuar?"))) return;
    const speech = new SpeechApi();
    this.speech = speech;
    speech.lang = this.s.locale();
    this.wake.set(handsFree);
    this.recording.set(!handsFree);
    speech.onresult = (e) => {
      const words = e.results[0][0].transcript.trim();
      const trigger = this.s.h.settings.wake;
      if (handsFree && !words.toLowerCase().startsWith(trigger.toLowerCase())) return;
      this.s.lock();
      this.s.go("home");
      this.s.modal.set("voice");
      this.text.set(handsFree ? words.slice(trigger.length).trim() : words);
      this.draft.set(null);
    };
    speech.onerror = () => this.mute();
    speech.onend = () => {
      this.recording.set(false);
      if (this.wake() && speech === this.speech)
        setTimeout(() => {
          if (this.wake() && speech === this.speech) speech.start();
        }, 500);
    };
    speech.start();
  }
  mute() {
    this.wake.set(false);
    this.recording.set(false);
    const s = this.speech;
    this.speech = undefined;
    if (s) {
      s.onerror = () => {};
      s.abort();
    }
  }
  async preview() {
    this.busy.set(true);
    try {
      this.draft.set(await request<Draft>("preview", { text: this.text() }));
    } catch (e) {
      this.s.report(e);
    } finally {
      this.busy.set(false);
    }
  }
  async confirmDraft() {
    try {
      this.busy.set(true);
      await this.s.send("capture", this.draft()?.proposal);
      this.close();
    } catch (e) {
      this.s.report(e);
    } finally {
      this.busy.set(false);
    }
  }
}
