;;; 7장: 모든 계획과 가장 싼 계획. 07-costs.lisp 다음에 load한다.
(in-package :shop-user)

(defun cost-of (plan)                   ; 계획 = (동작 비용 동작 비용 ...)
  (loop for (nil c) on plan by #'cddr sum c))

(format t "~%### :which :all — 모든 계획~%")
(dolist (p (find-plans 'ch07 :which :all :verbose 0))
  (format t "cost ~a: ~s~%" (cost-of p) (loop for (op nil) on p by #'cddr collect op)))

(format t "~%### :optimize-cost t — 가장 싼 계획~%")
(let ((p (first (find-plans 'ch07 :optimize-cost t :verbose 0))))
  (format t "cost ~a: ~s~%" (cost-of p) (loop for (op nil) on p by #'cddr collect op)))
