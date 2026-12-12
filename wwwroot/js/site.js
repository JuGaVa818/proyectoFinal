// Please see documentation at https://learn.microsoft.com/aspnet/core/client-side/bundling-and-minification
// for details on configuring this project to bundle and minify static web assets.

// Write your JavaScript code.

if (window.signalR && document.querySelector("[data-agency-id]")) {
    const connection = new signalR.HubConnectionBuilder()
        .withUrl("/hubs/circuits")
        .withAutomaticReconnect()
        .build();

    connection.on("CircuitStatusChanged", (status) => {
        document.querySelectorAll(`[data-agency-id="${status.sucursalId}"]`).forEach((row) => {
            const wasOpen = row.classList.contains("agency-disabled");
            if (wasOpen && !status.isOpen &&
                window.location.pathname.endsWith("/Consultas/Productos")) {
                window.location.reload();
                return;
            }
            row.classList.toggle("agency-disabled", status.isOpen);
            row.classList.toggle("text-secondary", status.isOpen);
            if (status.isOpen) {
                row.querySelectorAll("[data-stock-value]").forEach((cell) => {
                    cell.textContent = "—";
                });
            }
            const label = row.querySelector(".agency-status");
            if (label) {
                label.textContent = status.isOpen
                    ? status.message
                    : "CERRADO";
                label.classList.toggle("text-warning", status.isOpen);
            }
            const toggle = row.querySelector('input[name="abrir"]');
            const button = row.querySelector("button");
            if (toggle && button) {
                toggle.value = status.isOpen ? "false" : "true";
                button.textContent = status.isOpen ? "Cerrar circuito" : "Abrir circuito";
                button.classList.toggle("btn-success", status.isOpen);
                button.classList.toggle("btn-warning", !status.isOpen);
            }
        });
    });

    connection.start().catch((error) => console.error("SignalR connection failed:", error));
}
