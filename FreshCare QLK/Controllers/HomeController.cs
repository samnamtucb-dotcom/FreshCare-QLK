using FreshCare_QLK.Models;
using Microsoft.AspNetCore.Mvc;
using System.Diagnostics;
using System.Data.SqlClient;
using System.Collections.Generic;

namespace FreshCare_QLK.Controllers
{
    public class HomeController : Controller
    {
        [HttpGet]
        public ActionResult Index()
        {
            // Khởi tạo 2 danh sách chứa cảnh báo
            List<LoHang> canhBaoDo = new List<LoHang>();  // Quá hạn
            List<LoHang> canhBaoCam = new List<LoHang>(); // Cận date (<= 30 ngày)

            // Kết nối CSDL thông qua ADO.NET
            string connString = "Data Source=localhost ;Initial Catalog=FreshCareDB ;Integrated Security=True";
            using (SqlConnection conn = new SqlConnection(connString))
            {
                // Truy vấn SQL lấy các Lô hàng đang có Số lượng tồn > 0
                string query = "SELECT MaLo, MaSanPham, SoLuongTon, HanSuDung FROM LO_HANG WHERE SoLuongTon > 0";
                SqlCommand cmd = new SqlCommand(query, conn);
                conn.Open();

                using (SqlDataReader reader = cmd.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        DateTime hanSuDung = Convert.ToDateTime(reader["HanSuDung"]);
                        // Vòng lặp tính toán: DaysLeft = HanSuDung - NgàyHiệnTại
                        int daysLeft = (hanSuDung - DateTime.Now).Days;

                        LoHang lo = new LoHang
                        {
                            MaLo = Convert.ToInt32(reader["MaLo"]),
                            MaSanPham = Convert.ToInt32(reader["MaSanPham"]),
                            HanSuDung = hanSuDung,
                            SoLuongTon = Convert.ToInt32(reader["SoLuongTon"])
                        };

                        // Phân loại vào danh sách
                        if (daysLeft < 0)
                            canhBaoDo.Add(lo);
                        else if (daysLeft >= 0 && daysLeft <= 30)
                            canhBaoCam.Add(lo);
                    }
                }
            }

            // Gửi dữ liệu ra View bằng ViewBag
            ViewBag.CanhBaoDo = canhBaoDo;
            ViewBag.CanhBaoCam = canhBaoCam;

            return View();
        }

        [HttpPost]
        public ActionResult NhapKho(int maSanPham, int soLuong, DateTime ngaySanXuat, DateTime hanSuDung)
        {
            // Hệ thống tự động kiểm tra logic: Bắt buộc HanSuDung >= NgaySanXuat
            if (hanSuDung < ngaySanXuat)
            {
                ViewBag.Error = "Lỗi: Hạn sử dụng phải lớn hơn hoặc bằng Ngày sản xuất!";
                return View(); // Trả về form và báo lỗi
            }

            string connString = "Data Source=TEN_MAY_TINH;Initial Catalog=FreshCareDB;Integrated Security=True";
            using (SqlConnection conn = new SqlConnection(connString))
            {
                // Thực thi câu lệnh INSERT INTO xuống CSDL
                // Khởi tạo SoLuongTon ban đầu bằng đúng lượng nhập vào
                string query = @"INSERT INTO LO_HANG (MaSanPham, SoLuongTon, NgaySanXuat, HanSuDung) 
                         VALUES (@MaSP, @SoLuong, @NSX, @HSD)";

                SqlCommand cmd = new SqlCommand(query, conn);
                cmd.Parameters.AddWithValue("@MaSP", maSanPham);
                cmd.Parameters.AddWithValue("@SoLuong", soLuong);
                cmd.Parameters.AddWithValue("@NSX", ngaySanXuat);
                cmd.Parameters.AddWithValue("@HSD", hanSuDung);

                conn.Open();
                cmd.ExecuteNonQuery(); // Lưu vào Database
            }

            // Nhập kho thành công, quay về trang danh sách
            return RedirectToAction("Index");
        }
        [HttpPost]
        public ActionResult XuatKhoFIFO(int maSP, int soLuongMua)
        {
            string connString = "Data Source=localhost;Initial Catalog=FreshCareDB;Integrated Security=True";

            using (SqlConnection conn = new SqlConnection(connString))
            {
                conn.Open();

                // 1. Lấy danh sách lô hàng còn tồn, sắp xếp theo HSD tăng dần (Cũ nhất lấy trước - FIFO)
                string querySelect = "SELECT MaLo, SoLuongTon FROM LO_HANG WHERE MaSanPham = @MaSP AND SoLuongTon > 0 ORDER BY HanSuDung ASC";
                SqlCommand cmdSelect = new SqlCommand(querySelect, conn);
                cmdSelect.Parameters.AddWithValue("@MaSP", maSP);

                List<LoHang> danhSachLo = new List<LoHang>();
                using (SqlDataReader reader = cmdSelect.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        danhSachLo.Add(new LoHang
                        {
                            MaLo = Convert.ToInt32(reader["MaLo"]),
                            SoLuongTon = Convert.ToInt32(reader["SoLuongTon"])
                        });
                    }
                }

                // 2. Chạy vòng lặp trừ kho
                int soLuongCanTru = soLuongMua;

                foreach (var lo in danhSachLo)
                {
                    if (soLuongCanTru <= 0) break; // Đã trừ đủ số lượng khách mua thì dừng

                    if (lo.SoLuongTon >= soLuongCanTru)
                    {
                        // Nếu lô này đủ hàng để trừ
                        lo.SoLuongTon -= soLuongCanTru;
                        soLuongCanTru = 0;
                    }
                    else
                    {
                        // Nếu lô này không đủ, trừ sạch lô này rồi đi tiếp sang lô sau
                        soLuongCanTru -= lo.SoLuongTon;
                        lo.SoLuongTon = 0;
                    }

                    // 3. Cập nhật lại số lượng tồn mới xuống Database
                    string queryUpdate = "UPDATE LO_HANG SET SoLuongTon = @TonMoi WHERE MaLo = @MaLo";
                    SqlCommand cmdUpdate = new SqlCommand(queryUpdate, conn);
                    cmdUpdate.Parameters.AddWithValue("@TonMoi", lo.SoLuongTon);
                    cmdUpdate.Parameters.AddWithValue("@MaLo", lo.MaLo);
                    cmdUpdate.ExecuteNonQuery();
                }
            }

            // Xuất kho xong thì quay lại trang chủ
            return RedirectToAction("Index");
        }
    }
}
