# Cơ sở dữ liệu Robotics Lab

Website sử dụng Entity Framework Core 10 và MySQL. Xem [hướng dẫn cấu hình MySQL](MYSQL.md) để thiết lập chuỗi kết nối.

## Chạy website

```powershell
dotnet restore
dotnet run --project "web robotics.csproj" --launch-profile http
```

Trong môi trường Development, nếu chưa đặt `ConnectionStrings:MySqlDatabase`, website dùng SQLite tại `App_Data/robotics-development.db`. Trang công khai và trang quản trị dùng chung cơ sở dữ liệu này. Khi cấu hình MySQL, website chuyển sang dữ liệu trên máy chủ MySQL. Các môi trường khác yêu cầu chuỗi kết nối MySQL.

Mở [trang quản trị cục bộ](http://localhost:5192/quan-tri-noi-bo). Tài khoản mặc định là `admin` với mật khẩu `Admin@123` khi truy cập trực tiếp từ máy chạy ứng dụng ở chế độ Development. Có thể đặt mật khẩu riêng trong User Secrets bằng khóa `AdminAuth:Password`. Khi triển khai, đặt `AdminAuth__Password` từ kho bí mật của môi trường.

Khi khởi động với MySQL, ứng dụng áp dụng migration còn thiếu và nhập dữ liệu mẫu một lần trong transaction. Bảng `SeedHistory` đánh dấu đã nhập; khởi động lại không ghi đè chỉnh sửa hoặc phục hồi dữ liệu đã xóa.

## Các bảng

| Bảng | Nội dung |
| --- | --- |
| Members | Thành viên và các điểm nổi bật |
| Projects | Dự án, thông số, công nghệ, trạng thái và tính năng |
| Publications | Công bố khoa học, tác giả, DOI và năm |
| Articles | Bài viết Markdown, phân loại, cấp độ và thẻ |
| Documents | Tài liệu, phiên bản, kích thước và đường dẫn tải |
| SeedHistory | Trạng thái nhập dữ liệu mẫu |

Các bảng nội dung có khóa chính `Id`. Slug dự án và bài viết có chỉ mục duy nhất. Có chỉ mục phân loại và năm công bố. `Highlights`, `KeyFeatures`, `Tags` được lưu dạng mảng JSON và ánh xạ về `List<string>`.

Tên người phụ trách, tác giả và danh mục hiện được giữ dưới dạng chuỗi theo dữ liệu gốc; chưa thiết lập quan hệ khóa ngoại cho các trường này. `PublishedDate` giữ định dạng `dd/MM/yyyy` để tương thích giao diện.

Các trang công khai, tìm kiếm và chatbot lấy dữ liệu qua `IRoboticsDataService`. `RoboticsMockData` cung cấp dữ liệu mẫu cho bộ khởi tạo cơ sở dữ liệu.

## Cấu hình và chỉnh sửa

Đặt `ConnectionStrings:MySqlDatabase` trong User Secrets khi phát triển hoặc biến môi trường `ConnectionStrings__MySqlDatabase` khi triển khai. Có thể dùng MySQL Workbench để xem và quản lý dữ liệu trên cùng máy chủ.

## Thay đổi cấu trúc

```powershell
dotnet tool restore
dotnet ef migrations add TenThayDoi --output-dir Migrations/MySql
dotnet ef database update
```

Migration đầu tiên và model snapshot nằm trong `Migrations/MySql`. Sao lưu trước khi áp dụng migration trên dữ liệu thật. Với nhiều máy chủ ứng dụng, chạy migration ở bước triển khai trước khi khởi động đồng thời các máy chủ.

## Sao lưu

Dùng **Server → Data Export** trong MySQL Workbench để sao lưu schema `robotics_lab`.

Tham khảo: [EF Core migrations](https://learn.microsoft.com/en-us/ef/core/managing-schemas/migrations/).
