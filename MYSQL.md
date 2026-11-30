# Kết nối MySQL

Dự án kết nối trực tiếp đến MySQL Server 8.0+ qua MySql.EntityFrameworkCore. Cấu hình trên máy phát triển này trỏ tới `localhost:3306`, database `robotics_lab`. MySQL Workbench mở cùng database để xem và quản lý dữ liệu.

## Cấu hình trên máy phát triển

Trong Visual Studio, bấm phải dự án → Manage User Secrets, nhập cấu hình sau và thay thông tin cho phù hợp:

```json
{
  "ConnectionStrings:MySqlDatabase": "Server=localhost;Port=3306;Database=robotics_lab;User ID=robotics_app;Password=YOUR_PASSWORD;SslMode=Preferred;"
}
```

Lưu chuỗi kết nối trong User Secrets khi chạy Development. Khi triển khai, cấu hình biến môi trường `ConnectionStrings__MySqlDatabase` từ kho bí mật của máy chủ và dùng TLS phù hợp với máy chủ MySQL.

Tài khoản cần quyền tạo bảng, chỉ mục và đọc/ghi trên database đích. Có thể nhờ quản trị viên tạo database `robotics_lab` với bộ ký tự `utf8mb4` trước khi chạy.

## Khởi tạo

```powershell
dotnet tool restore
dotnet ef database update --context MySqlRoboticsDbContext
dotnet run --project "web robotics.csproj" --launch-profile http
```

Website cũng áp dụng migration khi khởi động và nạp dữ liệu mẫu một lần. SQL sinh ra để xem trước nằm tại `Migrations/MySql/schema.sql`.

Khi tạo migration mới, luôn chỉ rõ context:

```powershell
dotnet ef migrations add TenThayDoi --context MySqlRoboticsDbContext --output-dir Migrations/MySql
```

Tài liệu provider: https://dev.mysql.com/doc/connector-net/en/connector-net-entityframework-core.html
