$jobs = @(
    Start-Job { kubectl port-forward -n booking-service svc/api 8080:80 }
    Start-Job { kubectl port-forward -n booking-service svc/notification 8081:80 }
    Start-Job { kubectl port-forward -n booking-service svc/rabbit 15672:15672 }
    Start-Job { kubectl port-forward -n booking-service svc/prometheus 9090:9090 }
    Start-Job { kubectl port-forward -n booking-service svc/jaeger 16686:16686 }
    Start-Job { kubectl port-forward -n booking-service svc/grafana 3000:3000 }
)

Write-Host "Port-forwarding active (press Ctrl+C to stop):"
Write-Host "  Swagger UI:  http://localhost:8080/swagger"
Write-Host "  SignalR Hub: http://localhost:8081/notification"
Write-Host "  RabbitMQ UI: http://localhost:15672"
Write-Host "  Prometheus:  http://localhost:9090"
Write-Host "  Jaeger UI:   http://localhost:16686"
Write-Host "  Grafana:     http://localhost:3000"

try {
    while ($true) { Start-Sleep -Seconds 1 }
}
finally {
    Write-Host "Stopping port-forwards..."
    $jobs | Stop-Job
    $jobs | Remove-Job
}