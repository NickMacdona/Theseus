// Draws the diagrams named in the page's request block, each to a PNG and an SVG, and writes the results into the page
// as one base64 line for the caller to read from Edge's dump of the page. Run only from page.html.
(async () => {
    const request = JSON.parse(document.getElementById("request").textContent);
    const largestSide = 8000;
    mermaid.initialize({
        startOnLoad: false,
        securityLevel: "strict",
        htmlLabels: false,
        flowchart: { htmlLabels: false },
        suppressErrorRendering: true,
        deterministicIds: true,
        theme: request.theme,
        themeVariables: request.themeVariables || {},
        secure: ["secure", "securityLevel", "startOnLoad", "maxTextSize", "maxEdges", "htmlLabels", "flowchart",
            "suppressErrorRendering", "theme", "themeVariables", "themeCSS", "darkMode", "fontFamily"],
    });

    async function picture(svg) {
        const parsed = new DOMParser().parseFromString(svg, "image/svg+xml").documentElement;
        const box = parsed.viewBox && parsed.viewBox.baseVal;
        const width = Math.max(1, Math.ceil(box && box.width ? box.width : 300));
        const height = Math.max(1, Math.ceil(box && box.height ? box.height : 150));
        parsed.setAttribute("width", String(width));
        parsed.setAttribute("height", String(height));
        parsed.removeAttribute("style");
        const sized = new XMLSerializer().serializeToString(parsed);
        const url = URL.createObjectURL(new Blob([sized], { type: "image/svg+xml" }));
        try {
            const image = new Image();
            await new Promise((done, failed) => {
                image.onload = done;
                image.onerror = () => failed(new Error("The drawing could not be made into a picture."));
                image.src = url;
            });
            const scale = Math.min(request.scale, largestSide / Math.max(width, height));
            const canvas = document.createElement("canvas");
            canvas.width = Math.max(1, Math.round(width * scale));
            canvas.height = Math.max(1, Math.round(height * scale));
            const context = canvas.getContext("2d");
            context.scale(scale, scale);
            context.drawImage(image, 0, 0, width, height);
            const png = canvas.toDataURL("image/png").substring("data:image/png;base64,".length);
            return { png: png, svg: sized, width: width, height: height };
        } finally {
            URL.revokeObjectURL(url);
        }
    }

    const results = [];
    for (let i = 0; i < request.diagrams.length; i++) {
        try {
            const { svg } = await mermaid.render("diagram" + i, request.diagrams[i]);
            results.push(await picture(svg));
        } catch (error) {
            results.push({ error: String((error && error.message) || error) });
        }
    }

    const bytes = new TextEncoder().encode(JSON.stringify(results));
    let binary = "";
    for (let i = 0; i < bytes.length; i += 32768) {
        binary += String.fromCharCode.apply(null, bytes.subarray(i, i + 32768));
    }
    const out = document.createElement("pre");
    out.textContent = "THESEUS-DIAGRAMS:" + btoa(binary) + ":END";
    document.body.appendChild(out);
})();
