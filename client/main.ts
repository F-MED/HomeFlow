import { bootstrapApplication } from "@angular/platform-browser";
import { App } from "./app";

void bootstrapApplication(App);
if ("serviceWorker" in navigator) void navigator.serviceWorker.register("/sw.js");
